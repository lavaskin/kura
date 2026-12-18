# Architecture

kura is one app: an ASP.NET Core API that also serves the Angular site, on `127.0.0.1`, run on the machine that holds the images. There are no accounts: whoever can reach the port is the owner, and only the machine itself can (ADR 0002).

```
browser ──► 127.0.0.1:5080 (Kura)
              ├─ /api/*            ──► controllers ──► services
              ├─ a file in wwwroot ──► the site's built files
              └─ anything else     ──► wwwroot/index.html (the site's routes)
```

## The repo

| Path | What |
|---|---|
| `src/` | The Angular site: `app/pages/` (one folder per route), `app/components/` (shared components), `app/services/` (API clients), `app/models/` (the API's shapes), `app/shared/` (helpers), `app/ui/` (spartan's helm components) |
| `api/Kura/` | The API: `Controllers/`, `Models/` (requests and responses), `Http/` (how the app serves the site and errors) |
| `api/Kura.Tests/` | The API's tests: `Integration/` runs the whole app in memory against real files |
| `e2e/` | End-to-end tests, run against the published app |
| `scripts/` | The design system and comment checks |
| `deploy/` | Installing kura as a user service that deploys itself (`deploy.sh`, the units in `units/`), and the script's test |
| `docs/` | These docs, and the ADRs in `docs/adr/` |

## How a request is served

- **`/api/…`** goes to a controller. Every error under `/api` has an `{ "error": "..." }` body (`api/Kura/Http/ApiErrors.cs`, ADR 0007): an address with no controller is a 404, never the site, so a typo in the site's API calls fails loudly, and a wrong method is a 405.
- **A file the site's build made** (`main-….js`, `styles-….css`) is served from `wwwroot/`. Their names change with their contents, so browsers can keep them.
- **Any other page address** (a `GET` with no file extension) gets `index.html`, so the site's own routes open on a reload or from a link (`api/Kura/Http/Site.cs`). `index.html` is sent with `Cache-Control: no-cache`, so a new release reaches an open tab on its next load.

## One version

The version is `version` in `package.json`. The API's build reads it from there (`api/Directory.Build.props`), and `GET /api/status` reports it, so a release bumps one file.

## Developing

`npm start` runs the site on port 4202 with Angular's dev server, which forwards `/api` to the API that `npm run api` runs on port 5081. The published app (`npm run publish`) is self-contained for `linux-x64`, with the site in its `wwwroot/`, and runs from its own folder.
