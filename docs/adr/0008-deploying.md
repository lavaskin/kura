# 0008: Deploying from `main` on the machine itself

kura runs on the machine that holds the images, as a systemd user service, and that machine deploys each new commit on `main` by itself: `deploy/deploy.sh`, run by a user timer, builds it into a release folder and switches to it only once it's built and answering. How to install, check and roll back is in [setup.md](../setup.md#installing-it).

## The machine pulls; CI doesn't push

CI runs on GitHub's hosted runners ([0006](0006-ci-and-releasing.md)), which can't reach the machine, and that keeps a compromised package in a job away from personal files. Deploying from CI would mean giving GitHub a way into the account that owns the images. Instead the machine checks `main` every few minutes, as its owner, the way the owner's server builds its own apps. A release isn't needed: `main` only moves when a release is merged. `deploy/deploy.sh` (`deploy`), `deploy/units/kura-deploy.timer`

## Each release carries its own deploy script and units

The units are user units, since kura reads and moves its owner's files and needs no root. They're written to `~/.local/share/systemd/user/` (where software installed for one user puts its units, leaving `~/.config/systemd/user/` for the owner's own overrides). Each release keeps a copy of `deploy.sh` and the unit templates in `<release>/deploy/`, and every switch to a release writes that release's units, whether it's a deploy, a rollback, or going back after a failed start. A release that changes a unit takes effect with that release, and going back to a release brings back the units it ran with. `kura-deploy.service`, and `install` once there's a release, run `current/deploy/deploy.sh`, not the clone's: a deploy checks out the commit it's trying in the clone, so the clone's script is whatever commit was last tried, including one whose build failed because its script was broken. `deploy/deploy.sh` (`build`, `switch_to`, `install_units`, `install`), `deploy/units/kura-deploy.service`

## An installed copy finds its own settings

A script run from an installed copy (`<data>/current/deploy/` or `<data>/src/deploy/`) takes the data folder from its own path. Every run, installed copy or not, then takes the branch and port from `<data>/install.env`, which `install` writes with the ones it was given. `deploy.env` and the environment still win over that file. So the timer, which starts with none of the installer's environment, a rollback run by hand from a shell without it, and `install` run again from a checkout use the same settings as the install. The test runs the service's own command with none of the installer's settings in its environment to check that. A setting can't move the data folder once it's installed, since the units and the copy's own path name it. `deploy/deploy.sh` (`load_settings`, `install`)

## A changed setting takes effect at the next check

Each check renders the units with the current settings, and if they differ from the installed ones (after `KURA_PORT` changes), it writes them and restarts kura, so a change to `deploy.env` needs nothing else run. `deploy/deploy.sh` (`deploy`, `units_match`)

## Release folders, a `current` link, and a health check before it counts

Each deploy publishes into `releases/<yyyymmdd-hhmmss>-<commit>/` and points `current` at it (a new link renamed over the old, so the switch is atomic), then restarts kura and waits for `/api/status` to answer. A build that fails never touches what's running. A release that doesn't answer within `KURA_START_TIMEOUT` is switched back from and deleted, since there's nothing in it worth rolling back to. With no release to go back to, kura is stopped and `current` removed, so an `install` run again doesn't find a link and say kura is running. A release that answers is marked `STARTED`. Some releases are kept without ever having answered: one built while the pause command said to wait and then passed over when the branch moved on, and one that didn't answer while it said to wait. Rolling back by hand is pointing `current` at the newest earlier release marked `STARTED`, and going back to the release it left if that one doesn't answer either. The names are in UTC, so they sort in the order the releases were made even across a daylight saving change, which `prune_releases` and `rollback` rely on. `deploy/deploy.sh` (`deploy`, `switch_to`, `go_back_to`, `wait_until_up`, `rollback`, `release_before`)

## A commit that failed, or was rolled back from, is held

The timer would otherwise rebuild a broken commit every 5 minutes, or redeploy one the owner just rolled back from. So such a commit is written to `held`, and skipped until the branch moves on to another commit, which clears it once it deploys.

A rollback holds the branch's newest commit, the one the timer would deploy, not the commit of the release it leaves. Holding that one would let a second rollback, or a rollback while the branch's commit was already held for a failed build, bring back the commit the owner went back from. A rollback also marks the release it leaves (`ROLLED_BACK`), so a later rollback skips it rather than landing on a release the owner already turned away from. A release that's deployed again loses the mark. Both the hold and the mark are written only once the release it goes back to answers, so a rollback that fails changes nothing. `deploy/deploy.sh` (`hold`, `rollback`, `release_before`)

## The lock isn't passed to what the deploy starts

Deploys are serialised with `flock`, since a manual deploy or rollback can overlap the timer's. The lock is taken with `flock --close` around a second run of the script (`locked-deploy`), not on a file descriptor the script holds, because every process a deploy starts inherits the script's descriptors, and some outlive it: .NET's build servers stay running for minutes after a publish, and would hold the lock, so every deploy in that time would give up. `deploy/deploy.sh` (`holding_lock`)

## The build's steps are chained with `&&`

Bash ignores `set -e` inside a subshell or function whose status is tested (on the left of `||`, or in an `if`), so the steps of a build run that way would carry on past a failed `ng build` and publish what was left. `build` chains them with `&&` instead. For the same reason, a switch never runs inside a tested function: `switch_to` runs as a command of its own, so a failed step stops the script, and only `wait_until_up` is tested after it. `deploy/deploy.sh` (`build`, `deploy`, `rollback`)

## The script survives replacing itself

The first `install`, with no release yet, runs the clone's script, whose deploy checks out the commit it's deploying in that same clone, which can change `deploy.sh` under the running copy. Bash reads a script as it goes, so it could carry on in the middle of the new file. Everything is in functions, which bash reads whole before running, and the last line, `main "$@"; exit`, is read in one go, so nothing after the checkout is read from the file. `deploy/deploy.sh`

## A deploy gives its log time to be written

A deploy that builds or switches something sends its output through `tee`, to its log and the journal. When the deploy service's script exits, systemd stops whatever is left in the service, `tee` included, and `tee` runs at idle priority. So the last lines, which say why a deploy failed, could be lost. On exit the script hands its output back and gives `tee` up to five seconds to finish. It doesn't wait for `tee` to exit outright, since a build server the build left running can keep its pipe open. Old logs are pruned whenever a log starts, so failed deploys don't pile up past the 30 kept. `deploy/deploy.sh` (`start_log`, `finish_log`)

## Uninstalling stops the deploy before kura

A deploy in the middle of a switch restarts kura. If `uninstall` stopped kura first, a running deploy could start it again, and it would keep running after its units were deleted. So `uninstall` stops the timer and the deploy service before kura. `deploy/deploy.sh` (`uninstall`)

## Idle priority, and waiting for a pause command

kura, its deploys and `install`'s first build run at idle CPU and disk priority (`Nice`, `CPUSchedulingPolicy` and `IOSchedulingClass` in the units, `chrt` and `ionice` for `install`), so none of them takes time from anything else on the machine.

A deploy also waits while `KURA_PAUSE_COMMAND` exits 0, so a build doesn't start during something that needs every core even at idle priority, like a game; the timer tries again later. The same command pauses kura's indexing ([0009](0009-libraries-and-indexing.md)): it's written into `kura.service` as `Kura__PauseCommand`, quoted for systemd (a backslash and a double quote escaped, `%` doubled, so systemd hands kura the command as it's written in `deploy.env`), so changing it restarts kura with the new one at the next check like any other setting. A placeholder is only filled in by a deploy script that knows it, and the switch to a release is made by the script already running, so a release adding a placeholder runs with it unfilled until the next check, when its own script writes the units: kura treats a pause command that fails to run as "carry on". A build can take minutes, so the command is asked again once it's done. If a game started during the build, the release stays built but unused, and the first check after the game ends switches to it without building it again. A release that doesn't answer in time while the command says to wait is switched back from, but neither held nor deleted: an app at idle priority can be starved by a game without being broken, so the next check tries it again. The command is asked before switching back, while that release is still the one running.

The timer counts its 5 minutes from when the last check finished (`OnUnitInactiveSec`), so a slow build never has the next check queued behind it. That also means a check that never finishes would stop the timer for good, so the deploy service gets an hour (`TimeoutStartSec`) before systemd stops it: a `git fetch` or `npm ci` can hang on the network. `deploy/units/`, `deploy/deploy.sh` (`deploy`, `paused`, `render_unit`)

## Published compiled ahead of time

`npm run publish` turns on ReadyToRun, so the app starts with its code already compiled rather than compiling it as it's first used. That makes the first library opened after a start, and every end-to-end test, which each start an app of their own, much quicker, for about 12 MB more on disk. It's set on the command rather than in the project, since it only applies to a publish for one platform. `package.json` (`publish`)

## Built with the machine's own tools

A deploy builds with the Node and .NET SDK on the PATH systemd gives user services, which `install` checks rather than the PATH of the shell it's run from. They can be newer than CI's. CI pins the .NET SDK it tests with and warnings are errors (`api/Directory.Build.props`), so a warning that only a newer SDK raises fails a build that passed CI. The commit is then held, with the build's output in its log in `logs/`. `deploy/deploy.sh` (`install`, `build`)

## Started at login, not at boot

`kura.service` is wanted by the user's `default.target`, so it starts when its owner logs in. Lingering (starting user services at boot) isn't turned on: kura is used from a browser on the same machine, so there's nothing to serve before someone logs in, and turning lingering on needs a permission from the system's policy. `deploy/units/kura.service`

## The test runs the real script against a throwaway repo

`deploy/test-deploy.sh` runs `deploy.sh` and the real unit templates against a git repo it makes, whose build and publish are a few shell commands and whose "app" is a tiny Python server answering `/api/status`. A stand-in for `systemctl`, first on `PATH`, starts that app. The test has its own `XDG_CONFIG_HOME` and `XDG_DATA_HOME`, so it never touches the machine's real units or settings. A stand-in for `date` moves on a second each time it's asked, since releases and logs are named and sorted by the second, and the test would otherwise have to wait one out between deploys. CI runs it. `deploy/test-deploy.sh`
