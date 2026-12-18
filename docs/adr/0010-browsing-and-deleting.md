# 0010: Browsing and deleting

A library's page is one grid of its images, sorted and filtered from its address, with a viewer over it for one image at a time. Deleting sends an image's files to the desktop's trash. The endpoints are in [architecture.md](../architecture.md#libraries).

## The grid pages by a cursor of the sort key and the image's id

Every sort orders by its key and then the image's id, and a page's `next` cursor is the last image's key and id (`key:id`), so the next page is the images past that pair. It's a cursor rather than an offset so a page never repeats or skips an image when images arrive or go while you scroll. Each sort has one direction: newest and oldest added (the id, which only grows), file modified (the newest of the image's files that aren't missing, newest first), file size (largest first), resolution (width times height, largest first) and random. The key is written twice, side by side in each sort's `SortKey` in `ImageQuery`: as SQL for the query, and in C# from an image's response for the cursor; `BrowsingTests` pages through every sort two images at a time, which fails if they disagree. The comparison is built as an expression tree so one method serves every key type, with the values in a captured object so EF sends them as parameters rather than SQL literals. An image's size is its contents', so it's a column on `image`, filled from its files when the migration ran. `api/Kura/Libraries/ImageQuery.cs`, `api/Kura/Libraries/ImageService.cs` (`PageAsync`)

## Random is a seeded hash of the id, in a SQL function kura adds

Random has to be the same order on every page, and when the viewer asks for an image's neighbours, so it's ordered by a hash of the image's id and a seed, and reshuffling picks a new seed. SQLite has no seeded random function and no XOR operator, and multiplying the id by a constant gives an order that steps through the ids in visible strides, so kura registers `kura_shuffle` (SplitMix64's finaliser) on every connection it opens, with an EF interceptor, and maps `LibraryDb.Shuffle` to it. The cursor computes the same function in C#. `api/Kura/Data/LibraryDb.cs` (`Shuffle`, `SqlFunctions`)

## The grid's choices are in its address, and the viewer reads the same ones

Sort, seed, media types and inbox or archived are query parameters on the library's address (`browse-query.ts`), defaults left out, so a reload or a link shows the same grid. The viewer is a child route (`/libraries/:id/images/:imageId`) that keeps the query, so its previous and next are the grid's order, and the API works them out (`GET …/images/{id}` with the same parameters) rather than the site, since an image opened from its address may be one the grid hasn't loaded. Changing a choice replaces the address rather than adding to the history, so Back leaves the library rather than undoing filters one at a time. `src/app/shared/browse-query.ts`, `src/app/pages/library/grid-toolbar.ts`, `api/Kura/Libraries/ImageService.cs` (`DetailsAsync`)

## The viewer is drawn over the grid, which stays where it was

The viewer is routed into an outlet on the library's page, fixed over everything, so the grid underneath is never destroyed: its loaded pages, scroll position and selection are as they were when the viewer closes, and it scrolls the last image viewed into view and focuses it. The grid's state is an `ImageList` provided by the library's page, which the viewer injects to archive and remove images in the grid as it does them. Esc goes back in the history when the viewer was opened from the grid (the router's navigation state says so, and stepping carries it along while replacing the address), so Back after Esc doesn't reopen the viewer; opened from its address, it navigates to the grid instead. `src/app/pages/library/library.page.html`, `src/app/pages/library/image-list.ts`, `src/app/pages/image/image.page.ts` (`close`, `step`)

## The grid is virtualised by rows

The grid is Angular CDK's virtual scroll over rows of tiles, so only the rows on screen and a buffer either side are in the page, whatever the library's size. The columns come from the grid's width and the thumbnail size, and the tiles stretch to fill the row, so every row has the same height, which is what CDK's fixed-size strategy needs. Changing the thumbnail size or the window's width keeps the first image on screen in place. The next page loads when the rows loaded run out within two screens of where you are. `src/app/pages/library/image-grid.ts`

## New images join the grid only at the top

When the events stream says the library has newer images than the grid has seen, the grid asks for the ones added since (`?after=`, in its own order and filters). At the top of the grid they're shown at once: prepended when it's sorted newest first, or by loading the first page again in any other order, since they could belong anywhere in it. Scrolled down, they wait behind a "Show new images" button, since inserting them would move everything you're looking at, which during a library's first index would be every second. `src/app/pages/library/image-list.ts` (`loadNewer`, `showNewer`), `src/app/pages/library/image-grid.ts`

## Deleting moves files to the freedesktop trash, never deletes them

An image's files are moved into the trash the desktop's file managers use, as the [trash specification](https://specifications.freedesktop.org/trash/latest/) lays out, so they can be restored from the file manager. A file on the same mount as the home trash (`$XDG_DATA_HOME/Trash`, or `Kura:TrashFolder`, which the tests set) goes there, with an absolute path in its `.trashinfo`. A file on another mount goes to that mount's `.Trash/$uid` (only when `.Trash` is a real folder with the sticky bit) or `.Trash-$uid`, with a path relative to the mount, and if neither can be made the image is kept and the refusal says so, rather than copying a large file across disks. The mount is the longest mount point in `/proc/self/mountinfo` holding the file's real path, since two mounts of the same disk still can't rename between them. The `.trashinfo` file is created first with `CreateNew`, which claims the name against other programs trashing at once, then the file is moved with libc's `rename` itself rather than `File.Move`: .NET's move copies the file and deletes the original when the rename crosses devices, which happens on one mount too (a btrfs subvolume that isn't mounted on its own isn't in `mountinfo`), and without `overwrite` it hard-links the file into place and then unlinks the original, which leaves a copy in the trash when the original can't be removed (a folder kura can't write to). A rename that crosses devices is refused like a mount with no trash. An image whose files couldn't all be moved is kept, with the ones that moved marked missing. `api/Kura/Desktop/Trash.cs`, `api/Kura/Desktop/Mounts.cs`, `api/Kura/Libraries/ImageService.cs` (`DeleteAsync`)

## A deleted image is forgotten but its hash is remembered

Deleting an image removes it and its files from the database, and deletes its thumbnail, so whatever it had (tags, later) goes with it. Its SHA-256 goes into `deleted_image`, so if the same contents turn up again the indexer adds a new image marked `DeletedBefore`, in the inbox, rather than one that looks new. The mark stays on the image, archived or not. `api/Kura/Data/DeletedImage.cs`, `api/Kura/Indexing/Indexer.cs` (`ApplyAsync`)

## An image's file is served by its hash, in byte ranges

The viewer loads an image's file from `/api/libraries/{id}/originals/{sha256}`, the first of its files that isn't missing, with range requests so a large video can seek without downloading it all. It has the hash in its address for the same reason thumbnails do ([0009](0009-libraries-and-indexing.md)), so it's cached for good, and the viewer loads the next and previous images (not videos) in the background so stepping through is instant. `api/Kura/Controllers/ImagesController.cs` (`Original`), `src/app/pages/image/image.page.ts` (`load`)

## Show in folder asks the desktop's file manager over D-Bus

kura calls `org.freedesktop.FileManager1.ShowItems` on the session bus, which Dolphin, Nautilus, Nemo and Thunar answer by opening the folder with the file selected, rather than starting one file manager itself. It goes through `dbus-send`, so kura needs no D-Bus library; commas in the file's address are escaped, since `dbus-send` splits an array argument on them. `api/Kura/Desktop/FileManager.cs`

## An aspect ratio is exact only when it's short

The info panel's aspect ratio is the width and height divided by their greatest common divisor, but only while neither number is over 32; past that, it's a decimal with the shorter side as 1 (1:1.41, 2.37:1). Reducing every ratio exactly reads well for the sizes screens and cameras make (16:9, 4:3), but most of a real library is cropped, resized or drawn at odd sizes, which give ratios like 2894:4093 that say no more than the dimensions above them. 32 keeps the widest common ratio, 32:9, exact. An exact ratio is always the reduced one, so 1920×1200 is 8:5, not 16:10, since nothing says which unreduced form someone would expect. The decimal always has two places, so a nearly square 1919×1918 shows as 1.00:1 and isn't mistaken for a square's 1:1. `src/app/shared/aspect-ratio-pipe.ts`
