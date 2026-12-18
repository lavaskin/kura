# Setup

## Ports

| Port | What |
|---|---|
| 4202 | `npm start`, Angular's dev server |
| 5081 | `npm run api`, the API in development (`api/Kura/Properties/launchSettings.json`) |
| 5080 | The published app (`api/Kura/appsettings.Production.json`) |
| 4800 | The end-to-end tests' app, locally (`E2E_PORT` changes it) |
| 4810 | The end-to-end tests' app in CI |

They're chosen not to clash with the owner's other apps, which use 4200, 4201, 4400, 4410, 4600, 4610, 5071 and 5072.

## Settings

Settings are in `api/Kura/appsettings.json` (the published app's address in `appsettings.Production.json`), and any of them can be set with an environment variable (`Section__Key`) or a command-line argument (`--urls`).

| Setting | What it does | Default |
|---|---|---|
| `Urls` | Where the app listens. Keep it on `127.0.0.1`: kura has no sign-in (ADR 0002). | `http://127.0.0.1:5080`, or `5081` under `npm run api` |
| `AllowedHosts` | The host names a request may be addressed to. Keep it to the machine's own: it's what stops a web page reaching kura by DNS rebinding (ADR 0002). | `localhost;127.0.0.1` |
