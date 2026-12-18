# 0005: Testing against the real app

kura's tests run the real thing wherever they can: end-to-end tests drive the published app, and the API's tests run the whole app in memory against real files and databases. What to test and what not to is in [testing.md](../testing.md).

## End-to-end tests run the published app, not a mocked API

The owner's other web apps test their sites end to end against a mocked API, because their APIs need SQL Server and outside services. kura needs neither: SQLite and a temporary folder are all a library needs, so a test can run the real app cheaply. And kura's risks are exactly what a mock would hide: reading and moving files, thumbnails, the database, and search. So Playwright starts `artifacts/kura/Kura`, the same published app that's installed, and tests the site and API together. `playwright.config.ts`

## The end-to-end tests run what's published, so publish before running them

`npm run e2e` doesn't build or publish anything itself, like the other apps' tests against `dist/`: building in the test command would hide which step failed in CI, and locally it would rebuild on every run. Locally, an app already on the port is reused, so remember to stop one that's out of date. `playwright.config.ts` (`reuseExistingServer`)

## Integration tests use real SQLite files and folders

`WebApplicationFactory` runs the app in memory with a temporary web root and, once libraries arrive, temporary library folders. No in-memory database or fake file system: the code under test is the code that runs. `api/Kura.Tests/Integration/KuraFactory.cs`, `api/Kura.Tests/TempFolder.cs`

## Desktop only

Playwright has one project, at 1,440×900. kura is a desktop tool until using it from other devices is built, which brings a phone project with it. `playwright.config.ts`

## A test fails on any error the page throws

`e2e/fixtures.ts` collects uncaught page errors and fails the test if there were any, so an error that doesn't break what the test looks at still fails it. Tests import `test` and `expect` from there. `e2e/fixtures.ts`

## Vitest: one worker per spec file, a 15-second timeout

`isolate` stays on, so each spec file gets a fresh worker and memory doesn't build up across the suite, and `maxWorkers` is every CPU the run is given. Tests time out at 15 seconds rather than Vitest's 5, since self-hosted runners can be several times slower than a desktop. `vitest-base.config.mts`

## A flaky test fails CI

CI retries a failed end-to-end test once, and a test that only passes on its retry fails the run (`failOnFlakyTests`): flakiness is a race, usually in the app, and gets fixed rather than retried. `playwright.config.ts`

## jsdom stand-ins

jsdom has no `matchMedia` or `scrollIntoView`; `src/test-setup.ts` gives it harmless ones, and fixes the time zone, so specs behave the same on every machine. `src/test-setup.ts`
