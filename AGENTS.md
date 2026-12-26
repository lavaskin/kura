# AGENTS.md - kura

kura is a local booru: point it at a folder of images and tag, search and sort them in bulk from the browser. It's an Angular 22 site at the repo's root and an ASP.NET Core 10 API in `api/`, published as one app that serves both on `127.0.0.1`, on the machine that holds the images. Read `docs/architecture.md` before changing how it works, and `CONTRIBUTING.md` before picking up, starting or handing off a ticket.

## Rules

- **Run the checks for what you changed:** `npm test -- --watch=false`, `npm run test:api`, `npm run build` then `npm run publish` then `npm run e2e` (against that app), `npm run check:css` and `npm run check:comments`, and `bash deploy/test-deploy.sh` after changing `deploy/`.
- **The site and the API change together:** one ticket, one branch, one pull request.
- **The API's error bodies are `{ "error": "..." }`,** written for the person using kura: the site shows them as they are.
- **Controllers bind requests and call services, which do the work.** Requests and responses are records in `api/Kura/Models/`, never the database's entities.
- **The clock is the injected `TimeProvider`,** never `DateTime.Now` or `DateTimeOffset.UtcNow`, so tests can set it.
- **A template longer than about 20 lines goes in its own `.html` file** beside its component (`templateUrl`), pages above all; only short ones stay inline (`template`).
- **Every route has a `title`** (`app.routes.ts`); a spec fails on one without. The title strategy adds "| kura".
- **Never change the version** (`package.json`'s `version`, which the API reads too): it's bumped by hand when releasing (`CONTRIBUTING.md`). Do add `CHANGELOG.md` entries under `[Unreleased]` for anything someone using kura would notice.
- **Update all `@angular/*` packages together:** the framework's and `@angular/cdk` to the same version, and `@angular/cli` and `@angular/build`, which have patch releases of their own, to the newest of the same minor.

## Design

Before any change to the UI or its words, read `docs/design.md`: every rule for how kura looks and what it says. The ones broken most often:

- **Tailwind first:** custom CSS only where Tailwind has no way to say it (bracket values and selectors don't count), so an element's look is in its template.
- **Colours and sizes only from the theme** (`bg-background`, `bg-card`, `text-muted-foreground`, `text-primary`, `border`, `text-sm`, `text-title`), never Tailwind's palette, hex values or bracket values. The theme doesn't have Tailwind's palette at all, and `npm run check:css` fails on a palette colour, a bracket value or a text size off the scale in a template's or `host`'s classes, and on a hex colour, `@apply` or a `style` attribute, everywhere in `src/` but spartan's `src/app/ui/`. It doesn't read classes kept in a TypeScript constant (`src/app/shared/tags.ts`), so check those yourself.
- **spartan/ui for components:** its helm components live in `src/app/ui/` and are added with its CLI, never hand-written or restyled one by one (`docs/design.md`, Components).
- **The shared components,** not a hand-built copy: `EmptyState` and `LoadError`.
- **Loading is placeholders** (spartan's skeleton), never a spinner or "Loading…".
- **Words:** sentence case, and one word for each thing (an image, a file, a library: `docs/design.md`, Wording).

## Testing

Before writing or changing a test, read `docs/testing.md`. In short: user flows are end-to-end tests in `e2e/`, Playwright against the real published app with real folders and databases, never unit specs; the API's behaviour is integration tests in `api/Kura.Tests/Integration/` against real SQLite files and temporary folders; and unit tests are only for logic with real branching, the API's contracts, the project's conventions and bugs that really happened, never wording, CSS, icons, layout or that an element exists.

## Comments and ADRs

The code has no comments. A decision behind it (why it's this way when the obvious way would be wrong) is in `docs/adr/`, one ADR per topic: read the ADR for what you're changing before you change it, and add to it (`docs/adr/README.md`) rather than writing a comment. A hack gets a ticket, not a comment explaining it away. A test guarding against a real bug says which in its name.

- **Two kinds stay, since tools read them:** a `Not Tailwind: <why>` comment over a stylesheet rule (`npm run check:css` skips it) and tool directives (`@ts-expect-error`, `prettier-ignore`, shebangs: the full list is in ADR 0001).
- **`npm run check:comments`** fails CI on any comment in a file that isn't C# (TypeScript and JavaScript, HTML, CSS and SCSS, JSON, YAML, shell and Python). It's a ratchet: `scripts/comment-baseline.json` lists the comments a file may still have, and it's empty, so none may. `npm run check:comments -- --list [path]` lists any there are.
- **The API's comments** are checked by `lavaskin/workflows`' `check-comments` action, configured in `.github/check-comments.json` (migrations are skipped). With that repo cloned, `dotnet run --file <workflows>/check-comments/check-comments.cs -- check` runs it from this repo's root.
- **Clearing any that come in** (a merge, a file copied from elsewhere, a helm component from spartan's CLI): the `delete-comment` skill (`.agents/skills/delete-comment/`).

## Commands

| Task | Command |
|---|---|
| Site | `npm start` (port 4202, forwards `/api` to the API on 5081) |
| API | `npm run api` (port 5081) |
| Site unit tests | `npm test -- --watch=false` |
| API tests | `npm run test:api` |
| Build the site | `npm run build` |
| Publish the app | `npm run publish`, after `npm run build` (into `artifacts/kura/`, with the site inside) |
| End-to-end tests | `npm run e2e`, after `npm run publish` (each test starts the published app on a free port) |
| Add a migration | `dotnet tool restore`, then `dotnet ef migrations add <Name> --project api/Kura` (`docs/architecture.md`, Changing a library's database) |
| Design system check | `npm run check:css` |
| Comment check | `npm run check:comments` |
| Render the installed app's and the iPhone's icons | `npm run icons`, after changing `public/favicon.svg` (commit the PNGs it writes: `public/icons/` and `public/apple-touch-icon.png`) |
| Deploy script test | `bash deploy/test-deploy.sh` (needs `python3`, and what `install` checks for: `git`, Node 24 or later, `npm`, the .NET 10 SDK or later, `curl`, `flock`, `chrt` and `ionice`) |
| Install it as a service | `deploy/deploy.sh install` (`docs/setup.md`, Installing it) |

## CI

**Every workflow runs on GitHub-hosted `ubuntu-latest` runners.** CI installs `ffmpeg` (with `libaom` for AVIF/WebM test media) and `dbus` (`dbus-daemon`, for the API's folder picker tests), caches npm, NuGet and Playwright's Chromium, and runs `npx playwright install chromium` when the Chromium cache misses.

`.github/workflows/ci.yml` runs on every pull request and every push to `main`, as jobs side by side and one check over them, **CI**. **Site checks and unit tests**: install, type-check the end-to-end tests, the site's unit tests, the design system check, the site's comment check, and the site's runtime dependency audit. **Deploy script test**: the deploy script's test. **API tests and checks**: build the API alongside installing `ffmpeg` and `dbus`, the API's tests, the API's comment check, and the API's runtime dependency audit. **End-to-end tests**, a quarter on each of four runners: install, Chromium (on a cache miss), `ffmpeg`, the site's build and the API's build side by side, publish the app, and the end-to-end tests against it. A step runs even when an earlier one failed, unless it needs that one's output, so one run reports every failure: open the run to see which step it was. A failed end-to-end run uploads its report as the `playwright-report-1` through `-4` artifact (`npx playwright show-report <folder>`). Why it's set up this way: ADR 0006.
