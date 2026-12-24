# 0002: One app on the machine with the images

kura reads and moves files in folders on one machine, for one person, so it runs on that machine as a single app: the ASP.NET Core API serves the Angular site as well as `/api`, on `127.0.0.1`.

## The API serves the site, rather than a web server in front of it

There's one process to install, start and update, and the site and the API can never be out of step, since they ship in the same published folder. The site is built first and copied into the published app's `wwwroot/` (`api/Kura/Kura.csproj`, the `None` item with `LinkBase="wwwroot"`). It's a `None` item rather than `Content` so the Web SDK copies the files as they are, rather than treating them as static web assets and compressing each one at every publish. Publishing fails if the site isn't built (`RequireBuiltSite`), since an app with no pages would otherwise publish without complaint. `api/Kura/Kura.csproj`, `api/Kura/Http/Site.cs`

## The site's pages are a middleware branch, not a fallback endpoint

The site sends `index.html` for a page address, so its routes open on a reload: a `GET` or `HEAD` that no endpoint answered, outside `/api`, whose last segment has no file extension. A missing built file (`main-….js` from an older release) is then a 404 rather than HTML. It's middleware that runs after routing, rather than ASP.NET's `MapFallbackToFile`, because a fallback endpoint matches `/api` addresses too, and routing filters by method before it checks constraints: with a fallback there, a mistyped API call gets the site's HTML with a 200, a wrong method on a real API address gets a 404, or an unknown API address called with `POST` gets a 405, depending on how the fallback is limited. With no endpoint matching `/api` but the controllers', routing answers an unknown address with its 404 and a wrong method with its 405, and ADR 0007 gives both their error body. `api/Kura/Http/Site.cs` (`UseSite`, `IsPageAddress`)

## A file whose name stays the same is never cached

The build's JavaScript and CSS are named for their contents (`main-ASFDORKX.js`, `chunk-Cm625MJ-.js`, `styles-XHTEVSOY.css`), so a new release's are new names, and they're sent with no `Cache-Control` for the browser to keep. Every other site file keeps its name from one release to the next: `index.html`, which names the others, and everything from `public/` (`favicon.svg`, the manifest and its icons). Those are sent with `Cache-Control: no-cache`, both as files and as the page fallback, so the browser checks with kura on each load and gets a release's new copy straight away; one that hasn't changed is a 304, which on `127.0.0.1` costs nothing. Without it the browser guesses how long its copy stays fresh from the file's age, and an installed app's window kept showing the last release's icon after its mark was replaced.

`no-cache` is the default, and only a name shaped like the build's is left to the browser: a lowercase name, a dash, eight hash characters and `.js` or `.css`. The hash characters include lowercase letters, `-` and `_`, since the chunks' hashes are base64url, unlike `main`'s. A file added to `public/` is then never kept by mistake, while a built file taken for one that isn't hashed only costs a 304. `api/Kura/Http/Site.cs` (`SiteFiles`, `HashedFile`)

## The published app runs from its own folder

ASP.NET Core finds `wwwroot/` and `appsettings.json` in its content root, which is the working directory. The app is started from its published folder (the end-to-end tests' `kura` fixture, and the service's working directory), rather than overriding the content root in code, which `WebApplicationFactory` also sets for tests. `e2e/fixtures.ts`

## It's published self-contained

`npm run publish` publishes for `linux-x64` with the .NET runtime inside, so the app doesn't depend on which .NET runtimes the machine has. A rolling-release distribution can replace the system's .NET 10 with a newer major in an ordinary update, which stops a framework-dependent app from starting. `package.json` (`publish`)

## Localhost only, and no accounts

kura listens on `127.0.0.1`, so only the machine itself can reach it, and has no sign-in: whoever can reach it is the owner. Libraries can hold explicit images, so listening on the network needs a sign-in first, and is a ticket of its own.

- **Only `localhost` and `127.0.0.1` are allowed as the request's host** (`AllowedHosts`). Any web page open in the same browser can point a domain of its own at `127.0.0.1` (DNS rebinding) and then call kura's API as if it were kura's own page; its requests still name the attacker's domain as the host, so they're refused with a 400.
- **A change sent from another site's page is refused with a 403,** since the host check doesn't stop it. Any page open in the same browser can send a `POST` to `127.0.0.1` without asking first (no CORS preflight) when it has no body, `text/plain` or a form, and the browser sends it with kura's own address in `Host`. The page can't read the answer, but the change is made: a `POST …/tidy` with no body, guessing the library's id from its folder's name, would move every archived file. So every `/api` request but a `GET`, `HEAD` or `OPTIONS` is refused when its `Sec-Fetch-Site` is anything but `same-origin` (kura's own pages) or `none` (an address typed or bookmarked). `same-site` is refused too, since on `127.0.0.1` it's any other port, such as another app's dev server. A browser that doesn't send `Sec-Fetch-*` still sends `Origin` on a cross-site `POST`, so without `Sec-Fetch-Site` a request is refused when its `Origin` isn't its own `{scheme}://{host}` (`null` included). A request with neither header passes: it's curl, a script or the tests' `HttpClient`, not a page acting for someone else. It's middleware ahead of every endpoint, so an endpoint added later is covered without remembering it. Angular's dev server forwards `/api` keeping the browser's `Host`, so the dev site's `Origin` matches too. `api/Kura/Http/CrossSite.cs`, `api/Kura.Tests/Integration/CrossSiteTests.cs`
- **Every other way a page could change something is closed as well,** as a second guard. kura's endpoints that change things take a JSON body (a form's kind is refused with a 415), or `application/octet-stream` for adding a file, or none at all, and sending `application/json` or `application/octet-stream`, or a `PATCH`, `PUT` or `DELETE`, from another site makes the browser ask kura first, which kura refuses, since it allows no other origin. An endpoint that loses data names what it acts on in a JSON body rather than its address: restoring a snapshot is `POST …/snapshots/restore` with `{ "fileName": "…" }`, not `POST …/snapshots/{fileName}/restore`. `api/Kura/Controllers/LibrariesController.cs` (`RestoreSnapshot`)
- **The published app's address is in `appsettings.Production.json`,** not `appsettings.json`. ASP.NET Core reads `appsettings.json` after the `ASPNETCORE_` environment variables, so a `Urls` there would beat the development address `dotnet run` passes from `launchSettings.json`, and `npm run api` would start on the installed app's port.
- **Angular's dev server forwards `/api` to `127.0.0.1:5081`,** not `localhost`: Node can resolve `localhost` to `::1` first, where kura doesn't listen.

`api/Kura/appsettings.json`, `api/Kura/appsettings.Production.json`, `api/Kura/Properties/launchSettings.json`, `proxy.conf.json`

## One version, in `package.json`

The API's build reads `version` from `package.json` with a regular expression (`api/Directory.Build.props`), so a release bumps one file and `GET /api/status` reports the same version the Release workflow tags. An integration test compares the two. `api/Directory.Build.props`, `api/Kura.Tests/Integration/SiteTests.cs`

## Warnings are errors, except package advisories

The API builds with `TreatWarningsAsErrors`, so a nullable warning can't be left behind. NuGet's advisory warnings (`NU1901` to `NU1904`) are left as warnings: a newly published advisory would otherwise break every build, not only the audit step that's there to decide on it. `api/Directory.Build.props`
