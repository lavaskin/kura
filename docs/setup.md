# Setup

## Ports

| Port | What |
|---|---|
| 4202 | `npm start`, Angular's dev server |
| 5081 | `npm run api`, the API in development (`api/Kura/Properties/launchSettings.json`) |
| 5080 | The published app (`api/Kura/appsettings.Production.json`), and the installed one |
| 4800 | The end-to-end tests' app, locally (`E2E_PORT` changes it) |
| 4810 | The end-to-end tests' app in CI |
| 4820 | The deploy script test's stand-in app, locally (`KURA_TEST_PORT` changes it) |
| 4830 | The deploy script test's stand-in app in CI |

They're chosen not to clash with the owner's other apps, which use 4200, 4201, 4400, 4410, 4600, 4610, 5071 and 5072.

## Settings

Settings are in `api/Kura/appsettings.json` (the published app's address in `appsettings.Production.json`), and any of them can be set with an environment variable (`Section__Key`) or a command-line argument (`--urls`).

| Setting | What it does | Default |
|---|---|---|
| `Urls` | Where the app listens. Keep it on `127.0.0.1`: kura has no sign-in (ADR 0002). | `http://127.0.0.1:5080`, or `5081` under `npm run api` |
| `AllowedHosts` | The host names a request may be addressed to. Keep it to the machine's own: it's what stops a web page reaching kura by DNS rebinding (ADR 0002). | `localhost;127.0.0.1` |

## Installing it

kura is installed on the machine that holds the images, for the account that owns them, as a systemd user service that deploys each new commit on `main` by itself (ADR 0008). The machine needs `git`, Node 24 or later, the .NET 10 SDK or later, `curl` and `flock`.

```sh
deploy/deploy.sh install
```

It clones the repo into `~/.local/share/kura/src`, builds and publishes `main` into a release folder, starts kura on `http://127.0.0.1:5080`, and enables two user units: `kura.service` (the app, started at login) and `kura-deploy.timer`, which runs `kura-deploy.service` 5 minutes after the last check finished. Running it again is harmless.

| Path (under `~/.local/share/kura`) | What |
|---|---|
| `src/` | The clone the deploys build in, checked out at the last commit tried |
| `releases/<yyyymmdd-hhmmss>-<commit>/` | Published releases, the last 5 kept, each with its commit in `COMMIT` |
| `current` | A link to the running release |
| `logs/deploy-*.log` | One log per deploy that built something, the last 30 kept |
| `held` | A commit not to deploy: one whose build failed, which didn't start, or which was rolled back from. It's skipped until the branch moves on |

The units are in `~/.local/share/systemd/user/`, written again from `deploy/units/` by every deploy, so a release can change them.

### Deploy settings

`~/.config/kura/deploy.env`, if it's there, is read by every deploy, as `KEY=value` lines, and wins over the environment. `KURA_DATA`, `KURA_BRANCH` and `KURA_PORT` given in the environment when installing are also written into the deploy service, so its timer keeps using them.

| Setting | What it does | Default |
|---|---|---|
| `KURA_PAUSE_COMMAND` | A command run before each deploy: while it exits 0, deploys wait, so a build never competes with something that needs the CPU (a game) | None |
| `KURA_BRANCH` | The branch to deploy | `main` |
| `KURA_PORT` | The port kura listens on, on `127.0.0.1` | `5080` |
| `KURA_DATA` | Where the clone, releases and logs live | `~/.local/share/kura` |
| `KURA_REPO` | Where `install` clones from | `https://github.com/lavaskin/kura.git` |
| `KURA_START_TIMEOUT` | How many seconds a new release has to answer `/api/status` before it's rolled back | `60` |

### Checking it

```sh
systemctl --user status kura kura-deploy.timer   # running, and when the next check is
journalctl --user -u kura                        # kura's own output
journalctl --user -u kura-deploy                 # every check, including the ones with nothing to do
ls ~/.local/share/kura/logs                      # the deploys that built something
```

### Rolling back

```sh
~/.local/share/kura/src/deploy/deploy.sh rollback
```

It switches `current` to the release before the running one and restarts kura, and holds the commit it left, so the timer doesn't deploy it again until `main` moves on. Delete `~/.local/share/kura/held` to let it.

### Uninstalling

```sh
~/.local/share/kura/src/deploy/deploy.sh uninstall
rm -rf ~/.local/share/kura ~/.config/kura
```

The first stops and removes the units; the second removes the releases, logs and clone. Libraries keep their own `.kura/` folders either way.
