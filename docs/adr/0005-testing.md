# 0005: Testing against the real app

kura's tests run the real thing wherever they can: end-to-end tests drive the published app, and the API's tests run the whole app in memory against real files and databases. What to test and what not to is in [testing.md](../testing.md).

## End-to-end tests run the published app, not a mocked API

The owner's other web apps test their sites end to end against a mocked API, because their APIs need SQL Server and outside services. kura needs neither: SQLite and a temporary folder are all a library needs, so a test can run the real app cheaply. And kura's risks are exactly what a mock would hide: reading and moving files, thumbnails, the database, and search. So the end-to-end tests run `artifacts/kura/Kura`, the same published app that's installed, and test the site and API together. A test answers a request itself (`page.route`) only where the real app can't be made to: the folder picker's, since a real picker waits for a person at the desktop (the API's integration tests run it against a stand-in portal instead, [0009](0009-libraries-and-indexing.md)), and one made to fail once (a delete's 500, the events stream's 502), to see what the site does with a failure. Holding a request back and then sending it on is still the real app. `e2e/fixtures.ts`, `e2e/libraries.spec.ts`

## Each end-to-end test starts its own app

The `kura` fixture starts the published app for each test, on a port the system picks (`--urls http://127.0.0.1:0`, read back from the app's "Now listening on" line), with its own config folder in a temporary directory, and points the test's `baseURL` at it. Tests run in parallel, and the list of libraries is the app's own, so with one shared app a test adding a library would break another expecting none. A fixed port would also collide with an app left running, or another run on the same machine, which is why there's no port to configure. The app starts in well under a second. The fixture can stop and start it again on the same port, for what happens across a restart, and makes images with ffmpeg, which kura needs anyway. `e2e/fixtures.ts`

## The end-to-end tests run what's published, so publish before running them

`npm run e2e` doesn't build or publish anything itself, like the other apps' tests against `dist/`: building in the test command would hide which step failed in CI, and locally it would rebuild on every run. The fixture fails with that reminder when there's nothing published. `e2e/fixtures.ts`

## Integration tests use real SQLite files and folders

`WebApplicationFactory` runs the app in memory with a temporary web root and config folder, and tests add libraries from temporary folders, with images and videos made at test time (`TestMedia`: libvips for still images, ffmpeg for animations, BMPs and videos). No in-memory database or fake file system: the code under test is the code that runs, watcher included, so a test waits for what it expects (`KuraApp.Eventually`) rather than for a fixed time. A test that restarts kura starts a second app on the same config folder. Those tests are split into small classes by topic, since xUnit runs classes in parallel and a class's tests in turn. `api/Kura.Tests/Integration/KuraFactory.cs`, `api/Kura.Tests/Integration/KuraApp.cs`, `api/Kura.Tests/Integration/LibraryFolderTest.cs`, `api/Kura.Tests/TestMedia.cs`, `api/Kura.Tests/TempFolder.cs`

Stopping a test's app stops kura twice at once: `WebApplicationFactory` stops the host, and so does `app.Run()` as it ends. So every stop of the libraries waits for the same closing, or the second would return with a library's database still open, and a test that then writes over the file would have SQLite read the old one back from its `-wal`. `api/Kura/Libraries/LibraryService.cs` (`StopAsync`)

## Test files are made to look a few seconds old, and test waits are shortened

The indexer leaves a file changed in the last second for later, since it may still be being written, and Keep sorted waits three seconds after a change before moving files. Tests write complete files atomically and wait for Keep sorted's moves, so sitting out those defaults would add tens of seconds to each suite. Both helpers that make files set each one's modified time 5 seconds back (keeping the order they were made in), and both suites configure short test intervals through `Kura:FileSettle` (`00:00:00`) and `Kura:KeepSortedAfter` (`00:00:00.1`), leaving the production defaults untouched. `api/Kura/KuraOptions.cs`, `api/Kura/Indexing/Indexer.cs`, `api/Kura/Folders/Tidier.cs`, `api/Kura.Tests/Integration/KuraFactory.cs`, `api/Kura.Tests/TestMedia.cs` (`Settle`), `e2e/fixtures.ts` (`settle`)

## More tests at once than there are cores

The API's tests mostly wait: for the folder watcher, for Keep sorted, for a held request. One test class per core, xUnit's default, leaves a 4-core runner nearly idle, so it runs four per core. The end-to-end tests keep a browser and an app busy each, so in CI they get one worker per core, rather than Playwright's default of half of them. `api/Kura.Tests/xunit.runner.json`, `playwright.config.ts` (`workers`)

## A desktop project, and a phone project that runs one file

Playwright has two projects. `desktop` (Chromium at 1,440×900) runs every test file but `e2e/phone.spec.ts`, and `phone` (Chromium as a Pixel 7: 412 wide, touch, `isMobile`) runs only that one. Most of kura is desktop only and laid out the same at any width from 1,280px, so running every flow again as a phone would double the suite to test pages that have no phone layout. The phone's file holds the flows that do: someone on a phone going through the libraries page, a grid and the viewer by touch, and a touch on a touchscreen at desktop width, which is the phone project's touch with a desktop's window (`test.use`). Touches are sent through CDP's `Input.dispatchTouchEvent`, since Playwright's own `tap` has no drag or second finger, with a timestamp a frame apart for each move and the finger held still before it lifts: sent all at once they make a fling, and Chromium swallows the tap that stops one, as it does a person's. `playwright.config.ts`, `e2e/phone.spec.ts`

## A test fails on any error the page throws

`e2e/fixtures.ts` collects uncaught page errors and fails the test if there were any, so an error that doesn't break what the test looks at still fails it. Tests import `test` and `expect` from there. `e2e/fixtures.ts`

## Vitest: one worker per spec file, a 15-second timeout

`isolate` stays on, so each spec file gets a fresh worker and memory doesn't build up across the suite, and `maxWorkers` is every CPU the run is given. Tests time out at 15 seconds rather than Vitest's 5, since a CI runner can be several times slower than a desktop. `vitest-base.config.mts`

## A flaky test fails CI

CI retries a failed end-to-end test once, and a test that only passes on its retry fails the run (`failOnFlakyTests`): flakiness is a race, usually in the app, and gets fixed rather than retried. `playwright.config.ts`

## jsdom stand-ins

jsdom has no `matchMedia` or `scrollIntoView`; `src/test-setup.ts` gives it harmless ones, and fixes the time zone, so specs behave the same on every machine. `src/test-setup.ts`
