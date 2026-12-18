# 0009: Libraries and indexing

A library is a folder of images whose database, thumbnails and (later) snapshots live in a `.kura/` folder inside it, so the folder carries its own tags wherever it goes. kura keeps the list of libraries, opens each when it starts, indexes it, and keeps the index up to date while it runs. How it's laid out is in [architecture.md](../architecture.md#libraries).

## Each library opens its own database, upgraded by migrations when it opens

There's one SQLite database per library, `.kura/library.db`, rather than one for everything, so a folder moved to another machine or disk keeps its tags, and removing a library from kura's list leaves its `.kura/` as it was: adding the folder again picks the database up. Since there's nobody to run `dotnet ef database update` on each library by hand, kura applies the migrations itself when it opens one (`Database.MigrateAsync`). The `DbContext` isn't registered with dependency injection: each library opens its own (`LibraryDb.Open`), with a design-time factory so `dotnet ef migrations add` can build the model. The database runs in WAL mode, so the grid reads while the indexer writes, and the indexer's connection uses `synchronous=NORMAL`, which in WAL mode doesn't wait on the disk for every row: a crash can lose the last rows written, which the next pass writes again. `api/Kura/Data/LibraryDb.cs`, `api/Kura/Libraries/Library.cs` (`OpenAsync`), `api/Kura/Indexing/Indexer.cs` (`PassAsync`)

## The list of libraries is a file in the config folder, with an id made from the folder's name

`libraries.json` in `$XDG_CONFIG_HOME/kura/` (or `Kura:ConfigFolder`) has each library's id, name and path. The id is the folder's name as a slug (`blue-archive`, then `blue-archive-2`), so the address of a library reads as what it is, and it's kept when the library is renamed. It's written to a new file and renamed over the old, so a crash never leaves half a list. A list that can't be read is moved aside (`libraries.json.unreadable-<time>`) and kura starts with none, rather than not starting: a deploy would otherwise blame the new release for it and roll back. Nothing is lost, since each library's data is in its own `.kura/`. `api/Kura/Libraries/LibraryList.cs`, `api/Kura/Libraries/Slug.cs`

## Development keeps its own list of libraries

`npm run api` runs in the Development environment, whose settings point the config folder at `~/.config/kura-development/` rather than the installed kura's. kura opens every library on its list when it starts and applies its migrations, so a branch sharing the installed app's list would upgrade the real libraries' databases with migrations that may never be released, and two processes would index the same folders at once. `api/Kura/appsettings.Development.json`, `api/Kura/KuraOptions.cs`

## A folder can't be inside another library or hold one

Two libraries over the same files would index them twice, with two sets of tags that disagree, and the outer library's `.kura/` would be walked as the inner's. So adding refuses a folder inside a listed library or holding one, as well as one that's already listed. Only the list is checked, not the disk for other `.kura/` folders: walking a home folder looking for them would take minutes. `api/Kura/Libraries/LibraryService.cs` (`AddAsync`)

## An image is its contents, a file is where a copy of it is

An image is identified by its SHA-256, so the same picture saved twice is one image with two files, and its MD5 is kept beside it because that's what Danbooru looks images up by. A file is a path within the library, with the size and modified time it had when it was read: a file whose path, size and modified time haven't changed isn't read again. `api/Kura/Data/`, `api/Kura/Indexing/Indexer.cs` (`NeedsReading`)

## Files that go are marked missing, and a file with known contents takes over a missing one

A file that's gone is marked missing rather than deleted, and an image with no files left is kept, with its tags, so putting a copy back restores them. A pass handles what's gone before what's new, so a file moved or renamed is first marked missing at its old path, then found at its new one with contents kura knows: it takes over that missing row rather than adding another, so the image keeps one file and the move leaves nothing behind. Files kura couldn't read have no image, so they're deleted when they go. The grid only shows images with a file that isn't missing. `api/Kura/Indexing/Indexer.cs` (`MarkGoneAsync`, `ApplyAsync`), `api/Kura/Libraries/ImageService.cs`

## A file kura can't read is kept with the reason, and tried again only when that could help

A file that's cut off, corrupt, empty or needs ffmpeg that isn't there is a row with no image and a `Problem` saying why, written for the person reading the list, while the detail goes to the log. It's read again when it changes. A problem that isn't in the file itself (ffmpeg missing, a permission, a disk error, a timeout) is also tried again on a full pass, when a library opens, since it can go without the file changing. A problem in the file (cut off, corrupt, empty, no video) isn't (`ProblemInFile`): only changing the file can fix it, and trying it again would show indexing progress for it every time kura started, held at "0 of 1" while the pause command says to wait. libvips is lenient with truncated files by default and would make a grey thumbnail of a half-downloaded one, so thumbnails are made with `fail_on: truncated`. `api/Kura/Indexing/MediaReader.cs`

## Thumbnails are named by the image's hash, and cached for good

A thumbnail is `.kura/thumbnails/<first two of the hash>/<sha256>.webp`, WebP fitting within 512×512, with its colour profile kept so wide-gamut images don't shift. It's written to a temporary name and renamed into place, so a crash never leaves half a thumbnail that would count as made. The thumbnail address has the hash in it (`/api/libraries/{id}/thumbnails/{sha256}`) rather than the image's id, so it's sent with `Cache-Control: immutable`: the contents behind a hash never change, while an image id could be reused by another library given the same id after the first was removed. A full pass makes any thumbnail that's missing again. `api/Kura/Indexing/Thumbnails.cs`, `api/Kura/Controllers/ImagesController.cs`

## libvips comes with the app, and ffmpeg reads videos and BMPs

Thumbnails and dimensions come from libvips through NetVips, with `NetVips.Native.linux-x64` putting libvips inside the published app, as the app is self-contained ([0002](0002-one-app-on-the-machine.md)). That build of libvips reads PNG, JPEG, WebP, GIF and AVIF but not BMP, so BMPs, like videos, are decoded by ffmpeg into a PNG that libvips then thumbnails. ffmpeg is the one thing the machine needs installed: without it, videos and BMPs are listed as unreadable, saying so. A video's thumbnail is the frame 10% in, its dimensions are turned for a rotated phone video, and an image with more than one page (a GIF or WebP that moves) is an animation. NetVips' operation cache is off and each thumbnail uses one libvips thread, since each file is read once and the parallelism is kura's own threads. `api/Kura/Indexing/MediaReader.cs`, `api/Kura/Indexing/Ffmpeg.cs`

## Hidden files and folders, and links, are skipped

Anything whose name starts with a dot is skipped, `.kura` included, as are its contents: dot files are hidden for a reason (`._photo.jpg` from macOS, editors' temporary files), and they'd otherwise fill the list of files kura can't read. Symbolic links aren't followed, so a link to a folder can't loop or index files outside the library twice. `api/Kura/Indexing/FolderScan.cs`, `api/Kura/Indexing/IndexableFiles.cs`

## The watcher asks for the paths that changed, and a file still being written waits

A `FileSystemWatcher` over the whole folder collects the paths it hears about, and hands them to the indexer half a second after the last change, or three seconds after the first, so a burst of changes is one pass and constant changes somewhere can't hold the rest back for long. A changed path is checked as it is now: a folder that exists is walked, a file that exists is read, and anything under a path that's gone is marked missing, so a whole folder moved or renamed needs no special case. When the watcher loses track (its buffer overflowed), the indexer checks the whole folder. A file modified less than a second ago is left for a second and checked again, so a file being copied in isn't hashed half-written; one that's read half-written anyway is read again when it changes. When a library opens, a full pass catches what changed while kura wasn't running. A folder that's gone (a disk unmounted) makes the library unavailable rather than marking every file missing. `api/Kura/Indexing/FolderWatcher.cs`, `api/Kura/Indexing/Indexer.cs` (`PassAsync`, `RequestLaterAsync`)

## Indexing runs on a few threads of its own, at the lowest priority, and waits while the pause command says to

Reading files happens on up to four dedicated threads (half the CPUs the process may use), shared by every library, each of which lowers its own priority to nice 19 when it starts: on Linux nice is per thread, so `setpriority` with no thread id lowers only the calling one, and .NET's own thread priorities do nothing there. The installed service runs at idle priority already ([0008](0008-deploying.md)); the threads do it themselves for `npm run api` and anywhere else. A pass reads files on those threads and writes the results to the database one at a time on its own, so two copies of a new image can't both add it. Files are read oldest first, so after a library's first index the grid, which shows the newest added first, starts with the newest files rather than in whatever order the folder was walked.

Before each file, a thread asks `Kura:PauseCommand` (through `sh -c`) whether to wait, at most every two seconds; while it exits 0, every thread waits, and the library reports itself paused. The command runs only while there's something to index. One that takes more than ten seconds, or can't run, means carry on. `api/Kura/Indexing/BackgroundWork.cs`, `api/Kura/Indexing/PauseGate.cs`

## Memory goes back to the system after a pass

libvips allocates and frees a lot of memory across threads, and glibc keeps freed memory in per-thread arenas instead of returning it, so indexing a library of 1,500 images left the app holding a gigabyte. Three things bring that to about 250 MB, the same speed: workstation garbage collection rather than ASP.NET's default server collection (one person uses kura, and server collection keeps a heap per CPU), `malloc_trim` after every pass that read files, and `MALLOC_ARENA_MAX=2` in the service's unit. The arena limit has to be an environment variable: glibc fixes the number of arenas when the first is made, and .NET has started its threads before any of kura's code runs, so `mallopt` from the app is too late. `api/Kura/Kura.csproj` (`ServerGarbageCollection`), `api/Kura/Indexing/Malloc.cs`, `deploy/units/kura.service`

## The site hears about changes through one events stream

`GET /api/events` is a server-sent events stream of every library's status (its state, counts, indexing progress and a revision that goes up whenever its images change), sent whenever any changes and at most four times a second. The site keeps its list of libraries from it, so progress in the top bar and new images in the grid arrive without polling. When a library's revision changes, the grid asks for the images newer than the newest it has (`?after=`), which works because images are shown newest first by id; if more arrived than one page holds, it loads the first page again. The stream ends when kura stops, since a request left open would hold up shutting down. `api/Kura/Controllers/EventsController.cs`, `api/Kura/Libraries/LibraryService.cs` (`WatchAsync`), `src/app/services/libraries.service.ts`, `src/app/pages/library/image-grid.ts`
