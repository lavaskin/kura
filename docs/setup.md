# Setup

## Ports

| Port | What |
|---|---|
| 4202 | `npm start`, Angular's dev server |
| 5081 | `npm run api`, the API in development (`api/Kura/Properties/launchSettings.json`) |
| 5080 | The published app (`api/Kura/appsettings.Production.json`), and the installed one |
| 4820, 4821 | The deploy script test's stand-in app, locally, and the port it moves to when the test changes `KURA_PORT` (`KURA_TEST_PORT` changes the first) |
| 4830, 4831 | The same in CI |

They're chosen not to clash with the owner's other apps, which use 4200, 4201, 4400, 4410, 4600, 4610, 5071 and 5072. The end-to-end tests start an app for each test on a port the system picks.

## Settings

Settings are in `api/Kura/appsettings.json` (the published app's address in `appsettings.Production.json`), and any of them can be set with an environment variable (`Section__Key`) or a command-line argument (`--urls`).

| Setting | What it does | Default |
|---|---|---|
| `Urls` | Where the app listens. Keep it on `127.0.0.1`, and use `Kura:Network` to put kura on the network: the machine itself never signs in (ADR 0002). | `http://127.0.0.1:5080`, or `5081` under `npm run api` |
| `AllowedHosts` | The host names a request may be addressed to. Keep it to the machine's own: it's what stops a web page reaching kura by DNS rebinding (ADR 0002). With `Kura:Network` on, `<hostname>.local` and the machine's own IPv4 addresses are allowed too. | `localhost;127.0.0.1` |
| `Kura:Network` | `true` puts kura on the home network: it listens on every IPv4 address on the `Urls` port, and other devices sign in with its password to view its libraries ([Opening it from other devices](#opening-it-from-other-devices)). The installed service gets it from `KURA_NETWORK` ([Deploy settings](#deploy-settings)). | `false` |
| `Kura:ConfigFolder` | The folder kura keeps its list of libraries in (`libraries.json`), and its password (`sign-in.json`) and the keys that sign other devices' cookies (`keys/`); it can start with `~/`. The tests point it at a temporary folder. | `$XDG_CONFIG_HOME/kura`, or `~/.config/kura`; `~/.config/kura-development` under `npm run api` (`appsettings.Development.json`) |
| `Kura:TrashFolder` | The trash deleting sends files to when they're on the same mount (`files/` and `info/` inside, as file managers use them); it can start with `~/`. Files on other mounts go to that mount's own trash. The tests point it at a temporary folder. | `$XDG_DATA_HOME/Trash`, or `~/.local/share/Trash` |
| `Kura:PauseCommand` | A command run (with `sh -c`) before indexing each file, at most every `Kura:PauseCheckEvery`: while it exits 0, indexing waits. The installed service gets it from `KURA_PAUSE_COMMAND` ([Deploy settings](#deploy-settings)). | None: indexing never waits |
| `Kura:PauseCheckEvery` | How long kura keeps the pause command's answer, and waits between asking while it says to wait (`hh:mm:ss`). The end-to-end tests make it short, so a pause is seen at once. | `00:00:02` |
| `Kura:DanbooruUrl` | Where kura looks up suggestions. The tests point it at a stand-in, so they never reach Danbooru. | `https://danbooru.donmai.us` |
| `Kura:DanbooruEvery` | The least time between two requests to Danbooru (`hh:mm:ss`). | `00:00:01` |

## What kura needs on the machine

ffmpeg (`ffmpeg` and `ffprobe` on the PATH), to read videos, BMPs and AVIFs that move: without it, they're listed as files kura couldn't read, saying why, and once it's installed, Try again on the library's unreadable files page reads them. Everything else, libvips included, comes inside the published app.

Show in folder needs `dbus-send` (from `dbus`) and a file manager that answers `org.freedesktop.FileManager1` on the session bus that `DBUS_SESSION_BUS_ADDRESS` names, as Dolphin, Nautilus, Nemo and Thunar do. Without them, it says why it couldn't.

Choose…, beside the add library dialog's Folder field, needs a desktop portal on the session bus that `DBUS_SESSION_BUS_ADDRESS` names: `xdg-desktop-portal` and the backend for the desktop (`xdg-desktop-portal-kde`, `-gnome`, `-gtk` and the rest), which shows the desktop's own folder picker. Without one, it says why it couldn't, and the folder can still be typed.

## Installing it

kura is installed on the machine that holds the images, for the account that owns them, as a systemd user service that deploys each new commit on `main` by itself (ADR 0008). The machine needs `git`, Node 24 or later, the .NET 10 SDK or later, `curl`, `flock`, `chrt` and `ionice`, on the PATH systemd gives user services (`systemctl --user show-environment`), since that's where the deploys look for them, and kura itself needs ffmpeg ([above](#what-kura-needs-on-the-machine)).

```sh
deploy/deploy.sh install
```

It clones the repo into `~/.local/share/kura/src`, builds and publishes `main` into a release folder at idle priority, starts kura on `http://127.0.0.1:5080`, and enables two user units: `kura.service` (the app, started at login and restarted whenever it stops) and `kura-deploy.timer`, which runs `kura-deploy.service` 5 minutes after the last check finished. If the build fails or kura doesn't start, nothing is installed and the commit is held: fix it on `main` and run it again. Running it again is harmless. It keeps the branch and port it was installed with unless it's given others, and applies changed settings straight away.

To give kura a window of its own, install it from the browser at that address (Install page as app, in Chrome's or Brave's menu): it's installed as kura, with its mark, and opens on Libraries.

| Path (under `~/.local/share/kura`) | What |
|---|---|
| `src/` | The clone the deploys build in, checked out at the last commit built |
| `releases/<yyyymmdd-hhmmss>-<commit>/` | Published releases, named in UTC, the last 5 kept. Each has its commit in `COMMIT`, `STARTED` once it has answered, and the deploy script and units it runs with in `deploy/` |
| `current` | A link to the running release |
| `install.env` | The branch and port `install` was given, which the timer, the commands below and `install` run again use too |
| `logs/deploy-*.log` | One log per deploy that built or switched something, the last 30 kept |
| `held` | A commit not to deploy: one whose build failed, which didn't start, or which the branch was on when kura was rolled back. It's skipped until the branch moves on |

The units are in `~/.local/share/systemd/user/`, written from the release by every switch to it, so a release can change them, and going back to a release brings back its own.

### Deploy settings

`~/.config/kura/deploy.env`, if it's there, is read by every deploy and wins over the environment and `install.env`. It's run by bash, so quote a value with spaces in it: `KURA_PAUSE_COMMAND='pgrep -x game'`. A changed setting takes effect at the next check, which restarts kura if it's the port.

| Setting | What it does | Default |
|---|---|---|
| `KURA_PAUSE_COMMAND` | A command run before each deploy, and again before switching to what it built: while it exits 0, deploys wait, so a build never competes with something that needs the CPU (a game). kura gets it too, as `Kura:PauseCommand`, so its indexing waits as well | None |
| `KURA_BRANCH` | The branch to deploy | `main` |
| `KURA_PORT` | The port kura listens on, on `127.0.0.1` | `5080` |
| `KURA_NETWORK` | `on` puts kura on the home network too, as `Kura:Network` ([Opening it from other devices](#opening-it-from-other-devices)) | `off` |
| `KURA_DATA` | Where `install` puts the clone, releases and logs. It can't change once installed: to move kura, uninstall it and install it again | `~/.local/share/kura` |
| `KURA_REPO` | Where `install` clones from | `https://github.com/lavaskin/kura.git` |
| `KURA_START_TIMEOUT` | How many seconds a new release has to answer `/api/status` before it's rolled back | `60` |

### Opening it from other devices

A phone or another computer on the home network can view kura's libraries (the grid, a search and the viewer) once it signs in with kura's password. Everything that changes a library stays on the machine kura runs on.

1. Put `KURA_NETWORK=on` in `~/.config/kura/deploy.env`. The next check restarts kura listening on the network, or run `~/.local/share/kura/current/deploy/deploy.sh` to do it now.
2. Let the home network reach the port, and nothing else: with `ufw`, `sudo ufw allow from 192.168.1.0/24 to any port 5080 proto tcp`, with the home network's own range and kura's port. Never allow it from anywhere: kura is plain HTTP.
3. Set a password in Other devices on the libraries page, which also shows the address to open, `http://<hostname>.local:5080`. The name needs mDNS on the machine (Avahi, or systemd-resolved with `MulticastDNS=yes`); without it, open its address on the network instead (`http://192.168.1.20:5080`, say).
4. Open that address on the other device and sign in. It stays signed in for 180 days. Sign out every device, in Other devices, signs every other device out, and so does changing the password.

### Checking it

```sh
systemctl --user status kura kura-deploy.timer   # running, and when the next check is
journalctl --user -u kura                        # kura's own output
journalctl --user -u kura-deploy                 # every check, including the ones with nothing to do
ls ~/.local/share/kura/logs                      # the deploys that built or switched something
```

### Rolling back

```sh
~/.local/share/kura/current/deploy/deploy.sh rollback
```

It switches `current` to the newest earlier release that has run, skipping any it has gone back from before, and restarts kura with that release's units. It holds the newest commit on `main`, so the timer doesn't deploy it again until `main` moves on. Delete `~/.local/share/kura/held` to let it. If the release it goes back to doesn't start, kura goes back to the one it was on, and nothing is held.

### Restoring a snapshot

kura keeps snapshots of each library's database in the library's `.kura/backups/` folder: one for each day it had the library open (`library-YYYY-MM-DD.db`, the last 14), one from just before each upgrade of the database (`library-before-<migration>.db`, the last 3), and one of the database each restore replaced (`library-replaced-<time>.db`, the last 3). The library's settings page lists them, each with Restore, which works on a library that's unavailable too, as long as its folder is there. Everything done in kura since the snapshot is lost; the files in the folder stay as they are, and kura finds them again as it opens the library. Restoring the snapshot listed as Before a restore undoes a restore. A snapshot from before an upgrade only stays as it was if kura is [rolled back](#rolling-back) to the release before that upgrade first: otherwise kura upgrades it again as it opens it.

#### Restoring a snapshot by hand

Only for when kura itself won't start:

```sh
systemctl --user stop kura-deploy.timer kura
cd <library>/.kura
mv library.db library.db.replaced
[ -e library.db-wal ] && mv library.db-wal library.db.replaced-wal
[ -e library.db-shm ] && mv library.db-shm library.db.replaced-shm
cp backups/library-2026-12-18.db library.db
systemctl --user start kura kura-deploy.timer
```

The deploy timer is stopped too, so a deploy can't start kura partway through. The `-wal` and `-shm` files belong to the database being replaced: left in place, SQLite would apply them to the snapshot. Moved with it, `library.db.replaced` keeps any writes still in its WAL, so it can be put back the same way. Delete `library.db.replaced` and its `-wal` and `-shm` once the library looks right. Keep sorted stays as the snapshot had it: turn it off in the library's settings and Tidy again, since the restored tags may place images differently from where they are now.

### Uninstalling

```sh
~/.local/share/kura/current/deploy/deploy.sh uninstall
rm -rf ~/.local/share/kura ~/.config/kura
```

The first stops any deploy that's running and removes the units; the second removes the releases, logs and clone, the list of libraries and the password. Close the port in the firewall again if it was opened for other devices. Libraries keep their own `.kura/` folders either way: adding one again picks up its tags as they were.
