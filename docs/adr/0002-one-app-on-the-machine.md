# 0002: One app on the machine with the images

kura reads and moves files in folders on one machine, for one person, so it runs on that machine as a single app: the ASP.NET Core API serves the Angular site as well as `/api`, on `127.0.0.1`.

## The API serves the site, rather than a web server in front of it

There's one process to install, start and update, and the site and the API can never be out of step, since they ship in the same published folder. The site is built first and copied into the published app's `wwwroot/` (`api/Kura/Kura.csproj`, the `None` item with `LinkBase="wwwroot"`). It's a `None` item rather than `Content` so the Web SDK copies the files as they are, rather than treating them as static web assets and compressing each one at every publish. Publishing fails if the site isn't built (`RequireBuiltSite`), since an app with no pages would otherwise publish without complaint. `api/Kura/Kura.csproj`, `api/Kura/Http/Site.cs`

## Unknown `/api` addresses are 404s, before the site's fallback

The site's fallback sends `index.html` for any address nothing else answers, so its routes open on a reload. Without a catch-all for `/api/{**path}` ahead of it, a mistyped API call would get the site's HTML with a 200, and fail far from the cause. `api/Kura/Http/Site.cs` (`MapUnknownApiPaths`, `MapSiteFallback`)

## `index.html` is never cached

The built files' names change with their contents, so browsers can keep them; `index.html`'s name doesn't, and it names the others. It's sent with `Cache-Control: no-cache`, both as a file and as the fallback, so an open tab picks up a new release on its next load. `api/Kura/Http/Site.cs`

## The published app runs from its own folder

ASP.NET Core finds `wwwroot/` and `appsettings.json` in its content root, which is the working directory. The app is started from its published folder (the end-to-end tests' `webServer.cwd`, and the service's working directory), rather than overriding the content root in code, which `WebApplicationFactory` also sets for tests. `playwright.config.ts`

## It's published self-contained

`npm run publish` publishes for `linux-x64` with the .NET runtime inside, so the app doesn't depend on which .NET runtimes the machine has. A rolling-release distribution can replace the system's .NET 10 with a newer major in an ordinary update, which stops a framework-dependent app from starting. `package.json` (`publish`)

## Localhost only, and no accounts

kura listens on `127.0.0.1` (`Urls` in `appsettings.json`), so only the machine itself can reach it, and has no sign-in: whoever can reach it is the owner. Libraries can hold explicit images, so listening on the network needs a sign-in first, and is a ticket of its own. `api/Kura/appsettings.json`

## One version, in `package.json`

The API's build reads `version` from `package.json` with a regular expression (`api/Directory.Build.props`), so a release bumps one file and `GET /api/status` reports the same version the Release workflow tags. An integration test compares the two. `api/Directory.Build.props`, `api/Kura.Tests/Integration/SiteTests.cs`

## Warnings are errors, except package advisories

The API builds with `TreatWarningsAsErrors`, so a nullable warning can't be left behind. NuGet's advisory warnings (`NU1901` to `NU1904`) are left as warnings: a newly published advisory would otherwise break every build, not only the audit step that's there to decide on it. `api/Directory.Build.props`
