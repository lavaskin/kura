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
| `docs/` | These docs, and the ADRs in `docs/adr/` |

## How a request is served

- **`/api/…`** goes to a controller. An `/api/` address with no controller is a 404 with an `{ "error": "..." }` body, never the site, so a typo in the site's API calls fails loudly (`api/Kura/Http/Site.cs`).
- **A file the site's build made** (`main-….js`, `styles-….css`) is served from `wwwroot/`. Their names change with their contents, so browsers can keep them.
- **Any other address** gets `index.html`, so the site's own routes open on a reload or from a link. `index.html` is sent with `Cache-Control: no-cache`, so a new release reaches an open tab on its next load.

## One version

The version is `version` in `package.json`. The API's build reads it from there (`api/Directory.Build.props`), and `GET /api/status` reports it, so a release bumps one file.

## Developing

`npm start` runs the site on port 4202 with Angular's dev server, which forwards `/api` to the API that `npm run api` runs on port 5081. The published app (`npm run publish`) is self-contained for `linux-x64`, with the site in its `wwwroot/`, and runs from its own folder.
