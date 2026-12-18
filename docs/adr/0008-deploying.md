# 0008: Deploying from `main` on the machine itself

kura runs on the machine that holds the images, as a systemd user service, and that machine deploys each new commit on `main` by itself: `deploy/deploy.sh`, run by a user timer, builds it into a release folder and switches to it only once it's built and answering. How to install, check and roll back is in [setup.md](../setup.md#installing-it).

## The machine pulls; CI doesn't push

The CI runner runs as a locked-down system account that can't see anyone's home folder (`ProtectHome`), which is what keeps a compromised package in a job away from personal files. Deploying from CI would mean giving that account a way into the account that owns the images. Instead the machine checks `main` every few minutes, as its owner, the way the owner's server builds its own apps. A release isn't needed: `main` only moves when a release is merged. `deploy/deploy.sh` (`deploy`), `deploy/units/kura-deploy.timer`

## User units, in the data folder's systemd path, written by every deploy

The units are user units, since kura reads and moves its owner's files and needs no root. They're written to `~/.local/share/systemd/user/` (where software installed for one user puts its units, leaving `~/.config/systemd/user/` for the owner's own overrides), from the templates in `deploy/units/`, by every deploy rather than once at install, so a release that changes a unit takes effect with that release. The settings given at install (`KURA_DATA`, `KURA_BRANCH`, `KURA_PORT`) are written into the deploy service's `Environment=`, so a deploy started by the timer, with none of the installer's environment, uses them too; the test runs the service's own command with an empty environment to check that. `deploy/units/`, `deploy/deploy.sh` (`install_units`)

## Release folders, a `current` link, and a health check before it counts

Each deploy publishes into `releases/<yyyymmdd-hhmmss>-<commit>/` and points `current` at it (a new link renamed over the old, so the switch is atomic), then restarts kura and waits for `/api/status` to answer. A build that fails never touches what's running. A release that doesn't answer within `KURA_START_TIMEOUT` is switched back from and deleted, since there's nothing in it worth rolling back to. Rolling back by hand is pointing `current` at the release before. `deploy/deploy.sh` (`deploy`, `switch_to`, `wait_until_up`, `rollback`)

## A commit that failed, or was rolled back from, is held

The timer would otherwise rebuild a broken commit every 5 minutes, or redeploy one the owner just rolled back from. So such a commit is written to `held`, and skipped until the branch moves on to another commit, which clears it once it deploys. `deploy/deploy.sh` (`HELD`)

## The lock isn't passed to what the deploy starts

Deploys are serialised with `flock`, since a manual deploy or rollback can overlap the timer's. The lock is taken with `flock --close` around a second run of the script (`locked-deploy`), not on a file descriptor the script holds, because every process a deploy starts inherits the script's descriptors, and some outlive it: .NET's build servers stay running for minutes after a publish, and would hold the lock, so every deploy in that time would give up. `deploy/deploy.sh` (`holding_lock`)

## The build's steps are chained with `&&`

Bash ignores `set -e` inside a subshell whose status is tested (on the left of `||`, or in an `if`), so the steps of a build run that way would carry on past a failed `ng build` and publish what was left. `build` chains them with `&&` instead. `deploy/deploy.sh` (`build`)

## The script survives replacing itself

A deploy checks out the new commit in the clone the script runs from, which can change `deploy.sh` under the running copy. Bash reads a script as it goes, so it could carry on in the middle of the new file. Everything is in functions, which bash reads whole before running, and the last line, `main "$@"; exit`, is read in one go, so nothing after the checkout is read from the file. `deploy/deploy.sh`

## Idle priority, and waiting for a pause command

kura and its deploys run at idle CPU and disk priority (`Nice`, `CPUSchedulingPolicy`, `IOSchedulingClass`), so neither takes time from anything else on the machine. A deploy also waits while `KURA_PAUSE_COMMAND` exits 0, so a build doesn't start during something that needs every core even at idle priority, like a game; the timer tries again later. The timer counts its 5 minutes from when the last check finished (`OnUnitInactiveSec`), so a slow build never has the next check queued behind it. `deploy/units/`, `deploy/deploy.sh` (`deploy`)

## Started at login, not at boot

`kura.service` is wanted by the user's `default.target`, so it starts when its owner logs in. Lingering (starting user services at boot) isn't turned on: kura is used from a browser on the same machine, so there's nothing to serve before someone logs in, and turning lingering on needs a permission from the system's policy. `deploy/units/kura.service`

## The test runs the real script against a throwaway repo

`deploy/test-deploy.sh` runs `deploy.sh` and the real unit templates against a git repo it makes, whose build and publish are a few shell commands and whose "app" is a tiny Python server answering `/api/status`, with a stand-in for `systemctl` that starts it. It covers installing, a new commit, a failed build, a release that doesn't start, rolling back, the pause command, the timer's own environment, pruning and uninstalling, in about half a minute. CI runs it. `deploy/test-deploy.sh`
