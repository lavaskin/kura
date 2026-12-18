# 0006: CI and releasing

How the GitHub workflows check, release and link kura's work. The idea through all of them: `main` is what gets deployed, so everything reaching it is checked, a single run reports every failure at once, the self-hosted runner's own caches are used rather than GitHub's, and releasing is nothing more than merging a bumped version.

## One check, CI, with every step

CI is one job, so a pull request has one check to read, and each step runs whenever what it needs succeeded, so one run reports every failure rather than stopping at the first: publishing needs the site's build; the end-to-end tests need the published app and Chromium; the site's checks need Install; the API's tests, the deploy script's test, the design check, the API's comment check and both audits need nothing before them. A failed end-to-end run uploads its report and traces as the `playwright-report` artifact. `.github/workflows/ci.yml` (each step's `if`)

## CI runs on pushes to `main` too, and only cancels pull request runs

CI runs on pushes to `main` as well as on pull requests, to catch anything pushed straight to `main`. A new push to a pull request cancels that pull request's older run, but runs on `main` all finish. `.github/workflows/ci.yml` (`on.push`, `concurrency`)

## Every workflow runs on self-hosted runners

CI, Release and Link ticket run on self-hosted runners (`runs-on: [self-hosted, linux, x64]`, and `self-hosted: true` for Link ticket), which use none of the account's GitHub Actions minutes and are several times faster than GitHub's 2-CPU runners. A runner runs one job at a time, which is why CI is one job. With no runner online, jobs wait in the queue until one is. The deploy script's test uses ports 4830 and 4831 in CI (`KURA_TEST_PORT`), so a CI run on a developer's machine doesn't collide with a local run on 4820 and 4821; the end-to-end tests take a free port for each test ([0005](0005-testing.md)). The runner's machine needs ffmpeg, which kura and its tests use to read and make videos. `.github/workflows/ci.yml`

## CI leans on the runner's own caches

`setup-node`'s `package-manager-cache` is off because npm's cache stays on the runner between runs. `setup-dotnet` installs into the runner's tool cache (`DOTNET_INSTALL_DIR`), and NuGet's packages (the self-contained publish's runtime packs among them) stay in the runner's NuGet cache. `npx playwright install chromium` only downloads when the version changes; it doesn't take `--with-deps`, which needs root, so the runner's machine has Chromium's system libraries already. Node is 24 and the .NET SDK `10.0.1xx`, matching the owner's other apps. `.github/workflows/ci.yml`

## Where the type-checking happens

The end-to-end tests have their own step (`npx tsc -p e2e`), since Playwright runs them without checking types; the production build checks the site and its templates, and fails over the bundle budget in `angular.json`; the unit test step checks the specs; and the API's tests build the API with warnings as errors. `npm ci` fails if `package-lock.json` is out of step with `package.json`. `.github/workflows/ci.yml`, `e2e/tsconfig.json`

## The audits leave out what doesn't ship

`npm audit --omit=dev` checks only the packages that end up in the browser, and the NuGet audit restores only the app's project, not the tests'. High and critical advisories fail them. A newly published advisory can turn CI red on a pull request that didn't touch dependencies: fix it by updating the package, not by loosening the check. `.github/workflows/ci.yml`

## Releasing is merging a new version into `main`

The Release workflow makes a GitHub release (and its `vX.Y.Z` tag) for a pushed version (`version` in `package.json`) that has no tag yet. A push whose version is already tagged does nothing. The decision and the notes come from `release-plan`, an action in `lavaskin/workflows`, which reads the changelog's section for the version before anything is made, so a version bumped without its section releases nothing. The workflow runs one at a time and never cancels a run in progress. `.github/workflows/release.yml`

## Pull requests into `dev` are linked to their ticket by the branch name

GitHub only links a pull request to an issue for closing keywords in pull requests into the default branch, and ticket pull requests go into `dev`, so the Link ticket workflow links them itself: `feature/<n>-<desc>` is issue `#<n>` in this repo. It needs `TICKET_LINK_TOKEN`, a fine-grained token with Issues read and write and Pull requests read on this repo. Both it and `release-plan` live in `lavaskin/workflows` and are called at `@main`, so a fix reaches every repo once it's merged there. `.github/workflows/link-ticket.yml`, `.github/workflows/release.yml`
