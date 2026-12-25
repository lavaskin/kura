# Testing

A test is worth having when it can catch a real bug. One that checks fixed things (wording, classes, that an element is there) breaks on every wording or styling change, catches nothing, and adds to the suite's time. So write a test only for what this page asks for. A new file doesn't need a new spec, and a pull request adds a test only when the rules below ask for one. Why the tests are set up this way: [ADR 0005](adr/0005-testing.md).

kura's tests lean on end-to-end and integration tests, against the real app with real files and databases, because kura's risks are in files on disk, thumbnails, the database and search, which mocks would hide.

- [Test end to end](#test-end-to-end)
- [Write an integration test for](#write-an-integration-test-for)
- [Write a unit test for](#write-a-unit-test-for)
- [Don't test](#dont-test)
- [Running them](#running-them)
- [Writing an end-to-end test](#writing-an-end-to-end-test)

## Test end to end

User flows are end-to-end tests in a real browser (Playwright, in `e2e/`), against the published app: clicking through a page, dialogs, forms, keyboard shortcuts, navigation, and loading and error states.

Keep them few and broad: one test follows what someone does from start to end (add a library, find an image, tag it, find it by its tag), rather than one test per element.

## Write an integration test for

What the API does, through its HTTP endpoints, in `api/Kura.Tests/Integration/`: the whole app runs in memory (`WebApplicationFactory`), against real SQLite files and real folders in a temporary directory, never an in-memory fake of either. Test what each endpoint does with the files and the database, its refusals (`{ "error": "..." }` and the status code), and the rules it enforces.

- **`KuraApp`** runs one app with its own config folder (or a given one, to start kura again on the same libraries) and its own trash (`TrashFolder`), and has the calls tests make: adding a library (`AddIndexed` waits until it's indexed too), changing its settings, its images across pages in any sort and filters, searching (`Found`, `SearchRefused`), an image's details, changing images, tidying, snapshots, and `Eventually` for what happens in the background, like a file the watcher picks up. Wait for what you expect, never for a fixed time. A call tests also expect to be refused comes in two: one named after its HTTP method that gives the response as it came (`PatchImages`), to check with `Refused`, and one that fails the test unless it worked and gives what it answered (`ChangeImages`). A request more than one class makes belongs here. Looking up suggestions finds nothing at its address unless it's started with a `StandInDanbooru` (`Start(services: danbooru.Use)`). Its `Client` is the machine itself; `OtherDevice()` is a client of its own from another address on the home network, with its own cookies (or a `CookieContainer` given, to keep a device signed in across a restart), and `network: true` starts kura with `Kura:Network` on.
- **`TestMedia`** makes images, animations, BMPs, videos and broken files at test time (`Picture` for one with detail, the same at any size and format for the same seed, which similar images need), so each test's folder holds exactly what it's about, and makes them look a few seconds old, so the indexer reads them straight away. It needs ffmpeg, built with libaom for the AVIF that moves.
- **`SessionBus`** runs a D-Bus bus of the test's own, and **`StandInPortal`** answers for the desktop's portal on it, choosing what its `Answer` says, for the folder picker: pass the bus's address to `KuraApp` (`sessionBus:`). Every other app gets no session bus, so no test opens a picker on the desktop.
- **`WaitingTrash`** is the real trash with a pause in it, for what happens when two requests overlap: `HoldAfter(n)` holds whichever request moves the nth file to the trash until `Release()`, and `Holding` says when it's held. Start the app with it in place of the trash (`Start(services: services => services.AddSingleton<Trash, WaitingTrash>())`) and get it back with `kura.Service<Trash>()`. Checking that a second request waits for the held one is the one wait that can't be for what's expected, since the second never finishes while the first is held: give it a couple of seconds to get ahead, then release the first.
- **`WaitingMediaReader`** is the real file reader with a pause in it, for what happens while the indexer has read a file but not saved it: `HoldOn(path)` holds the next read of that file once it's been read, until `Release()`, and `Holding` says when it's held. Start the app with it in place of `MediaReader`, as `WaitingTrash` is for the trash.
- **`LibraryFolderTest`** is the base for a class whose tests each get a library folder and config folder of their own (`Start()` runs kura on them, `StartIndexedAsync(images)` also adds the folder, waits until it's indexed and gives each image's id by its file name, for tests that use the ids, `StopAsync` stops it to start again, `MakeImages` makes a different image at each path, `OnDisk` lists the PNGs in the folder, `RunSql` runs SQL on the library's database (`Database`), to make a save fail with a trigger, and `RollBackBefore` takes the database back to before a migration, with kura stopped). **`SnapshotFolderTest`** adds the snapshots folder and which migrations a database has, for the classes about snapshots. xUnit runs test classes side by side but a class's tests one after another, and tests that wait on the watcher take a second or more each, so keep a class to a few of them, grouped by topic.

What the deploy script does, in `deploy/test-deploy.sh`: it runs `deploy/deploy.sh` and the real units against a git repo it makes, with a stand-in app and `systemctl` ([ADR 0008](adr/0008-deploying.md)). A change to what the script does gets a check there, and a check guarding a bug that really happened ends its name with `(regression: <what went wrong>)`.

## Write a unit test for

- **Logic with real branching,** kept in plain functions and classes so it can be tested without a page or a database: parsing a search, the tag implication graph, how folder names turn into tags. Test its edges, not every value it can return.
- **The API contracts the site depends on,** where the code does more than pass data through.
- **Convention tests** that keep new code within the project's rules: every route has a title (`app.routes.spec.ts`).
- **A bug that really happened,** with its name saying which bug, so nobody deletes it as a test of something obvious: `"… (regression: <what went wrong>)"` in TypeScript, `…_regression_<what_went_wrong>` in C#. Not a comment: the repo has none ([ADR 0001](adr/0001-no-code-comments.md)).

## Don't test

- **Fixed wording or copy,** including text built by a function when the test only checks the words.
- **CSS or utility classes, icons, layout, or that an element exists.** `docs/design.md` and `npm run check:css` cover how things look, and a missing element is plain on the page.
- **Accessibility attributes** (`aria-label`, `role`), except where a test reads one because it's behaviour (`aria-current`, `aria-selected`).
- **Inputs passed straight on to a child, spartan's own behaviour, and HTTP calls that only pass data through.**
- **A component or helper just because it exists.**

When a test in this list breaks after a change, delete it rather than updating it. `data-testid`s are only for a test that needs one.

## Running them

```sh
npm test -- --watch=false                                        # the site's unit tests (npm test watches)
npx ng test --watch=false --include='src/app/shared/**/*.spec.ts' # some of them
npm run test:api                                                 # the API's integration and unit tests
npm run test:api -- --filter SiteTests                           # some of them
npm run build && npm run publish                                 # the end-to-end tests run the published app
npm run e2e                                                      # every end-to-end test; npx playwright test e2e/app.spec.ts for one file
npx playwright test --ui                                         # pick tests and watch them run
npx playwright show-report                                       # the last run's report, with a trace of each failure
npx tsc -p e2e                                                   # type-check them: Playwright doesn't
bash deploy/test-deploy.sh                                       # the deploy script, against a throwaway repo
```

Each end-to-end test starts `artifacts/kura/Kura` for itself, on a free port with its own config folder (the `kura` fixture in `e2e/fixtures.ts`), so tests never see each other's libraries: publish again after changing the app. Every test runs at desktop width (1,440×900), but `e2e/phone.spec.ts`, which runs as a phone (a Pixel 7, touch) for the pages with a phone layout ([ADR 0005](adr/0005-testing.md)): a test of how something works by touch or at phone width goes there. The API's tests and the end-to-end tests need ffmpeg, to make their videos and images, and the API's need `dbus-daemon` (from `dbus`), for the folder picker's bus.

## Writing an end-to-end test

- **Import `test` and `expect` from `./fixtures`,** not from `@playwright/test`. Each test then gets its own kura, and fails if the page throws an error nothing catches.
- **Make a test's library with the `kura` fixture:** `kura.folder(name)` for a folder in its temporary directory, and `kura.image(folder, path, colour, size)`, `kura.images(folder, 'frame-%03d.png', count)` (as many different images as a test needs, from one ffmpeg), `kura.picture(folder, path, 'testsrc2' or 'mandelbrot')` and `kura.resized(folder, original, path, size, flipped)` (a picture with detail, and the same one at another size or in another format, or flipped into one that doesn't look like it, for similar images: a solid colour has none to compare), `kura.animation(folder, path)` and `kura.video(folder, path, seconds)` for files in it, and its trash is `kura.trash`. Videos are WebM (AV1), since Playwright's Chromium can't play H.264. Add the library through the page when adding is what the test is about, and with `addLibrary` when it isn't. `kura.stop()` and `kura.start()` restart the app on the same port and libraries. `test.use({ network: true })` starts it with `Kura:Network` on, and `kura.onTheNetwork` is its address through the machine's own address on the network, where the page is another device, while `kura.url` (the `baseURL`) stays the machine itself. `kura.danbooru.set(md5, post)` gives the stand-in for Danbooru a post to find, since a test's app never reaches the real one. `kura.pause()` holds indexing, as the pause command does while a game runs, and `kura.resume()` lets it go on. The fixture has kura keep the pause command's answer for a tenth of a second (`Kura:PauseCheckEvery`), less than the folder watcher waits before handing a new file to the indexer, so a file added after `pause()` isn't read. Images indexed in one pass get their ids in the order they're read, not the order they were made, so a test that needs an order sorts by something it chose, like resolution.
- **Use the helpers in `e2e/fixtures.ts`** rather than writing them again: `addLibrary(page, folder, images)` adds a library and waits until that many images are indexed, `importFolders(page, libraryId, choices)` runs a new library's folder import and waits for it, `imageIds(page, libraryId)` gives each image's id by its file name (up to 500 images), and `imageTiles(page)` and `expectTiles(page, fileNames)` find and check the grid's images. `holdNext(page, method, matches)` holds the next request that matches until `release()`, and its `sent` resolves once the page has sent it, for what happens while a request is under way. `holdNextAnswer(page, matches)` lets the request through and holds its answer instead, for a change made after kura read what it's about to send. `failOn(folder, 'INSERT ON image_tag')` makes a library's database refuse a change, for work in the background that fails, until the function it returns is called. `expectStaysOpen(dialog)` waits out any closing animation before checking a dialog is still there, since one that's closing is visible until it ends.
- **Find things by role and visible text,** the way a person would: `getByRole('button', { name: 'Add library' })`, `getByLabel('Folder')`. A `data-testid` only where there's no other way. Don't find things by CSS classes, spartan's included. Count a page's images within `main` (`getByRole('main').getByRole('img')`): the top bar's mark is an image too.
- **Assert what the person sees change,** and, where it matters, what changed on disk.
- **Test shared behaviour once,** on one page, not on every page that uses it.
- **Flaky means a race,** usually in the app: reproduce it with `npx playwright test --repeat-each 40 --retries 0`, and fix the race rather than raising a timeout.
