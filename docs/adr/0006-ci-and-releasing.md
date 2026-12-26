# 0006: CI and releasing

How the GitHub workflows check, release and link kura's work. The idea through all of them: `main` is what gets deployed, so everything reaching it is checked, a single run reports every failure at once, GitHub's hosted runners keep public pull requests off personal machines, and releasing is nothing more than merging a bumped version.

## Jobs side by side, and one check, CI, over them

Because the repository is public and GitHub-hosted runners are free and unlimited, independent suites run in separate jobs side by side: **Site checks and unit tests** (no .NET or system packages needed), **Deploy script test** (no `npm ci`, NuGet cache or system packages needed), **API tests and checks**, and **End-to-end tests** split over four runners (`--shard`), each building and publishing the app for itself: that's faster than waiting for another job to build and hand over the self-contained output. The `CI` job needs them all and fails unless every one passed, so a pull request has one check that says whether everything did.

Within the heavier jobs, independent setup overlaps so a runner doesn't sit idle waiting on `apt-get` or a single toolchain: the API job installs `ffmpeg` and `dbus` while `dotnet build` runs, and each end-to-end shard runs `apt-get` (`ffmpeg`, with `NEEDRESTART_SUSPEND=1` to skip the throwaway VM's service scan), `npm ci` plus `ng build`, and `dotnet build` together before `npm run publish -- --no-build`. Each later step runs whenever what it needs succeeded, so one run reports every failure rather than stopping at the first. A failed end-to-end run uploads its report and traces as a `playwright-report-<shard>` artifact. `.github/workflows/ci.yml` (`needs`, each step's `if`)

## CI runs on pushes to `main` too, and only cancels pull request runs

CI runs on pushes to `main` as well as on pull requests, to catch anything pushed straight to `main`. A new push to a pull request cancels that pull request's older run, but runs on `main` all finish. `.github/workflows/ci.yml` (`on.push`, `concurrency`)

## Every workflow runs on GitHub-hosted `ubuntu-latest` runners

CI, Release and Link ticket run on GitHub's `ubuntu-latest` runners. Since the repository is public, GitHub-hosted runners are free and unlimited, always available without depending on a personal machine staying awake, and isolated in fresh VMs rather than exposing a self-hosted machine to untrusted pull requests. The end-to-end tests take a free port for each test ([0005](0005-testing.md)), and the deploy script's test uses its default ports (`4820` and `4821`) in the runner's isolated VM. `.github/workflows/ci.yml`, `.github/workflows/link-ticket.yml`, `.github/workflows/release.yml`

## CI caches npm, NuGet and Playwright's Chromium

`setup-node` caches npm's cache (`cache: npm`), and `actions/cache` caches `~/.nuget/packages` (keyed on the API's `.csproj` files, and on the job, since only publishing downloads the runtime and the ReadyToRun compiler) and `~/.cache/ms-playwright` (keyed on `package-lock.json`, with a prefix restore key so only a Playwright version bump redownloads Chromium). `npx playwright install chromium` runs only on a Chromium cache miss without `--with-deps`: `ubuntu-latest` already ships Chromium's shared libraries, whereas `--with-deps` re-ran `apt-get` on every run just to download extra font packages. `apt-get` installs `ffmpeg` (for test videos and AVIF animations) and, in the API job, `dbus` (`dbus-daemon`, for the folder picker tests). Node is 24 and the .NET SDK `10.0.1xx`. `.github/workflows/ci.yml`

## Installing packages has a time limit, and overlapping commands label their output

`apt-get` can stall on a slow mirror until the job's own time limit, so the two parts of an install that use the network, `update` and `install --download-only`, get 60 seconds each and up to three tries. Unpacking has a limit (120 seconds) but no second try: stopping it halfway can leave the package database needing repair, so it fails the step instead. The limit runs inside `sudo`, as root, so it can stop `apt-get`.

The API's build and the package install run alongside other work, so each line of their output starts with whose it is, as it happens, and each says how long it took. Keeping the output in a file until the end would lose it when a stalled job is cancelled, which is when it's needed. `scripts/ci/install-packages.sh`, `scripts/ci/labelled.sh`

## Where the type-checking happens

The end-to-end tests have their own step (`npx tsc -p e2e`), since Playwright runs them without checking types; the production build checks the site and its templates, and fails over the bundle budget in `angular.json`; the unit test step checks the specs; and the API's tests build the API with warnings as errors. `npm ci` fails if `package-lock.json` is out of step with `package.json`. `.github/workflows/ci.yml`, `e2e/tsconfig.json`

## The audits leave out what doesn't ship

`npm audit --omit=dev` checks only the packages that end up in the browser, and the NuGet audit restores only the app's project, not the tests'. High and critical advisories fail them. A newly published advisory can turn CI red on a pull request that didn't touch dependencies: fix it by updating the package, not by loosening the check. `npm audit` does not retry a request that hangs, and npm's own `fetch-timeout` cannot be relied on to stop every hang (nor does shortening it retry a slow registry), so the step puts a 30-second limit outside npm with `timeout --kill-after=5`, trying up to three times only when it runs out of time (exit `124` or `137`) so advisories and other errors still fail on the first try. `.github/workflows/ci.yml`

## Releasing is merging a new version into `main`

The Release workflow makes a GitHub release (and its `vX.Y.Z` tag) for a pushed version (`version` in `package.json`) that has no tag yet. A push whose version is already tagged does nothing. The decision and the notes come from `release-plan`, an action in `lavaskin/workflows`, which reads the changelog's section for the version before anything is made, so a version bumped without its section releases nothing. The workflow runs one at a time and never cancels a run in progress. `.github/workflows/release.yml`

## Pull requests into `dev` are linked to their ticket by the branch name

GitHub only links a pull request to an issue for closing keywords in pull requests into the default branch, and ticket pull requests go into `dev`, so the Link ticket workflow links them itself: `feature/<n>-<desc>` is issue `#<n>` in this repo. It needs `TICKET_LINK_TOKEN`, a fine-grained token with Issues read and write and Pull requests read on this repo. Both it and `release-plan` live in `lavaskin/workflows` and are called at `@main`, so a fix reaches every repo once it's merged there. `.github/workflows/link-ticket.yml`, `.github/workflows/release.yml`
