# Changelog

All notable changes to kura are documented here. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.13.0] - 2026-12-28

### Added

- Turn Danbooru suggestions on or off per library in its settings, keeping existing suggestions when turned off (#178).
- Choose whether ratings and suggestions are on when adding a library (#178).

### Changed

- Undoing a tag with Ctrl+Z deletes it if adding it made a new tag that nothing else uses (#179).
- Y adds only the suggested tags the library already has, with the suggested rating, and Shift+Y adds every suggestion, new tags included (#180).
- The cards in a library's settings, Import from folders and a tag's page have clearer headers and shorter descriptions (#181).

## [0.12.1] - 2026-12-27

### Changed

- Hide the Safe mode switch in the top bar for libraries with ratings off (#171).

## [0.12.0] - 2026-12-25

### Added

- Swipe down on the viewer's info sheet on a phone to close it (#159).

### Changed

- A library's header shows how many images match the current search and filters rather than the library's total (#159).
- At phone width a library's page starts straight with the search box, without its name, count or More menu (#159).

### Fixed

- Opening a dropdown menu by clicking or tapping no longer highlights its first item (#159).
- A library no longer shows too low an image count for a moment after it finishes indexing (#162).
- The list of snapshots no longer fails to load if an old one is deleted while it's being read (#162).
- A dialog can't be closed while what it was asked to do is under way, so images deleted leave the grid and can be brought back, and a library being added doesn't open after Cancel (#114).
- The Other devices dialog no longer shows an old "Password changed" while a new password is typed (#114).
- Going back while an image is being deleted takes it out of the grid, and going back while a library or tag is being added no longer opens its page (#114).
- Duplicates, Unreadable files, the list of snapshots, a tag's page and Tidy no longer miss a change made while they're loading (#114).
- The similar images cut-off is saved when you leave the page straight after moving it (#114).
- A category's colour that couldn't be saved goes back to the one it had, and can be chosen again (#114).
- Tidy's description shows a category's name with spaces rather than underscores (#114).
- Import from folders no longer shows an error from another library's import (#115).
- When Import from folders can't review the folders again after a change, it says so and offers Try again (#115).
- New tag starts in the default category when the tags page is filtered by a category that's been deleted (#115).
- A tag's images no longer flash when its aliases, parents or children change (#115).
- A half-typed alias, or an error from a change still under way, no longer carries over to the next tag's page (#115).
- Merging into a tag that was renamed or deleted in the meantime shows the tag's new name (#115).
- Opening another tag while a rename is being saved no longer gives the renamed tag the other one's category and description, or holds up saving the other (#115).
- Leaving Import from folders straight after pressing Import no longer brings you back to that library (#115).
- What you type in Add an alias while another alias is being added is kept (#115).
- Installing kura with the network on shows the right address for other devices when the machine's name includes a domain (#116).

## [0.11.0] - 2026-12-25

### Added

- A file added through the API can be sent with the web address it came from (#155).

## [0.10.0] - 2026-12-25

### Added

- Sort the tags page by Least images, to find tags nothing uses (#130).
- Delete tags from the tags page, without being asked for one no image has (#130).

### Changed

- On the tags page and in a tag's parents and children, a tag's name opens its page and its image count opens its images (#130).
- The tags page lists each tag's name, category, image count and Delete, in that order (#130).
- An image's rating is above its tags in the viewer, triage, buckets and the grid's selection panel (#131).
- A tag another of an image's tags implies shows what implies it in place of its ×, even when it was added too, and Backspace passes over it (#131).
- Tags an image got from its folders are no longer marked with a folder icon (#131).
- Removing a tag from more than 100 images says how many lose it, and how many keep it because another tag implies it (#131).

### Fixed

- Closing the viewer on an image that no longer matches the grid's filter, such as one just archived out of the inbox, no longer loads the rest of the library (#111).
- An image archived and moved back, or rated out of safe mode and back, in the viewer is in the grid again (#111).
- An image archived, moved back or rated in the viewer so that it matches the grid's search is added to the grid (#111).
- An image deleted or archived while the grid is loading no longer comes back into it (#111).
- Undoing an archive while searching for `inbox` or `archived` puts the images back in the grid (#111).
- Select all counts the images again after some are archived, and the panel no longer says "All 0 selected" (#111).
- New images no longer go missing from the grid when they arrive while it's reloading (#111).
- Undoing accepted tag suggestions deletes the new tags they created when nothing else uses them, and shows them as new suggestions again (#128).
- Keyboard focus moves to the next control, not the top of the page, when the focused one goes (#110).
- A "same everywhere" folder choice is kept when only one folder with that name is left (#109).
- Importing from folders no longer makes a character in a crossover folder imply every series in its name (#109).
- Undoing a Tidy that stopped partway removes the folders it made (#109).
- Tidy's summary no longer lists a folder as removed when its files can't be moved (#109).
- A file whose only copy was just removed from disk can be added again (#109).
- Files with very long names can be deleted and brought back (#109).
- A folder whose name ends in a space can be added as a library (#109).
- Tag suggestions still show up to ten tags when some have many matching aliases (#109).
- A quoted search with a space after its category (`"character: hu tao"`) finds its tag (#109).
- New files in a folder with emoji in its name no longer take tags from its subfolders (#109).
- A failed snapshot restore no longer forgets the last Tidy or turns Keep sorted off (#108).
- Reopening a library whose folder was replaced on disk reads the replacement database instead of keeping a stale connection (#108).
- Tidy, Undo the last Tidy, turning Keep sorted on and restoring a snapshot are refused as soon as an import from folders starts, and deleting a folder-level or fallback category is refused while a Tidy runs (#108).
- Listing duplicates or similar images during a delete, and deleting an image while kura indexes another copy of it, no longer fail (#108).
- Taking off a tag with the keyboard no longer moves the focus to a × that has just come back (#147).
- Acting on unreadable files or duplicates leaves the focus where you've moved it meanwhile (#147).
- A delete that can't be saved puts back every file it moved to the trash (#147).
- A library that's busy, or being removed, no longer holds up the others (#148).
- Changing categories just as a snapshot restore starts is refused, rather than lost to the restore (#148).
- Dragging a selected set out of the grid copies all of its images, not only the first (#112).
- A selection box no longer starts with no mouse button held, after letting go just outside the grid (#112).
- The overlay for dropping files no longer stays over the grid when new images arrive during the drag (#112).
- Tags, Archive them and Make a set can't be changed once the files are being added, rather than being ignored (#112).
- Triage them works when the inbox folder's name has a quote in it (#112).
- When adding files fails to start, the keyboard focus goes back to the Add button (#112).
- A delete that's refused in the viewer says why (#113).
- `Ctrl+Z` pressed in the viewer while the next image loads goes back to the image it changes (#113).
- Deleting an image in the viewer straight after `→` no longer leaves the next image's `←` going to the deleted one (#113).
- A rating that couldn't be saved no longer stays pressed, on that image or the next (#113).
- Backspace in the tag field after undoing one takes the same tag off again, not the one before it (#113).
- The tag field recognises a tag that's there already with a space beside its category's colon (`character: hu tao`) (#113).
- Tags that couldn't be loaded while typing say so, rather than "No tags match" (#113).
- Editing triage's presets before they've loaded no longer shows every key as empty (#113).
- A rating pressed twice in the viewer just before `→` is cleared, rather than saved twice (#113).
- `Ctrl+Z` pressed twice in the viewer while an image loads shows both changes undone (#113).
- When Try again fails in the buckets dialog, the keyboard focus stays on it (#113).

## [0.9.1] - 2026-12-24

### Changed

- kura's mark is ク in a Japanese storehouse, simpler than the kanji 蔵 it was (#105).

### Fixed

- A favorite in Safari on an iPhone, and kura on its home screen, show kura's mark rather than a "K" (#105).

## [0.9.0] - 2026-12-24

### Added

- Duplicates lists similar images too, in pairs: the same picture at another size, in another format or cropped, with how alike they are and the larger one suggested (#17).
- Compare a pair of similar images side by side or overlaid, keep one (which takes the other's tags and rating, and sends its files to the trash), or mark them not duplicates for good (#17).
- Similar images in the viewer, for an image that looks like others, and `similar:` in a search (#17).
- Choose how alike two images must be to count as similar, with a slider on the Duplicates page (#17).
- Open kura from a phone or another computer on the home network with `KURA_NETWORK=on`: other devices sign in with a password set in Other devices on the libraries page, and can view libraries but not change them (#19).
- The library's settings count the pairs of similar images in the Duplicates row, and open Duplicates while there are any (#17).
- A phone layout for the libraries page, a library's grid and the viewer, below 768px wide: the header's buttons in a More menu, the filters in a Filter menu, three or four columns of tiles, a choice of small or large thumbnails, and a viewer that fills the screen. Scrolled down, the search box stays at the top with Back to the top beside it (#97).
- Swipe between images in the viewer on a phone, or tap the left or right of the screen (zoomed in too), pinch or double-tap to zoom, tap the middle to hide its bar, and open an image's tags and info from the bottom with Info (#97).
- Auto-hide controls in the viewer: with it on, the bar, the info panel and the pointer fade away after 3 seconds without touching anything, leaving just the image, and come back when the mouse moves (#29).
- Tag and rating suggestions from Danbooru, looked up by each image's MD5 hash from the library's settings, by hand or automatically, for the inbox or every image (#15).
- Suggestions from the file names Danbooru gives its downloads, for images it doesn't know (#15).
- Add or dismiss an image's suggestions in the viewer, triage and buckets, or press Y to add them all, and make a new name an alias of a tag you have (#15).
- Add only the suggested tags the library already has with Add existing tags, or have it suggest no others with Suggest only existing tags in its settings (#15).
- Search for `suggestions` to find the images with some waiting (#15).
- Each image has a source, the web address it came from: looking it up on Danbooru saves it, and the viewer's info panel shows it and can add, change or clear it (#102).

### Changed

- Safe mode shows only general and sensitive images, hiding unrated ones too, so turn it off to triage new images (#79).
- Tag fields no longer suggest a tag that's there already (on the image, on every image selected, on a preset's key or a bucket), and say so when it's typed in full (#81).
- The viewer's Info button shows a background while the info panel is open (#29).

### Fixed

- In safe mode, the Duplicates page blurs questionable and explicit images rather than showing them (#17).
- Another website open in the same browser can no longer start a Tidy, or undo one, in a library (#83).
- A finger dragged across the grid on a touchscreen scrolls it rather than selecting the images it passes (#97).

## [0.8.0] - 2026-12-23

### Added

- Search by file name with `file:`, matching part of a name (`file:hu_tao`) or a whole one with `*` (`file:*.png`) (#90).

## [0.7.0] - 2026-12-22

### Added

- Add files to a library from kura, by dropping them on its page or with Add files in its header: kura copies them into its inbox folder and says which it has already (#73).
- A batch of files can be tagged and archived as it's added, so a library kept sorted files them straight into their place (#73).
- A tag an image got from its folders is marked with a folder icon (#73).
- Tidy's summary says when it flattens a folder that rates its images by its name (#73).
- Restore a library's snapshot from its settings, even while the library is unavailable, and undo the restore from the snapshot kura makes before it (#31).
- Group variants of an image or a comic's pages into a set, shown as one tile in the grid, stepped through with `↑` and `↓` (wrapping around at its ends) and reordered in a strip in the viewer, triaged together one at a time, and searchable with `set:any` and `set:none` (#18).
- In safe mode, the viewer blurs a questionable or explicit image, in a set's strip or opened by its address, behind a warning with Show anyway, and a set's badge in the grid still counts them (#18).
- Undoing a delete puts the image back in its set, making the set again if the delete ended it (#18).
- Add files has Make a set, which puts the images added into one set as kura reads them, ordered by file name (`2.png` before `10.png`) (#87).

### Changed

- The empty inbox says how to add files, and the Folders card in a library's settings says new files wait in the inbox until they're archived (#73).
- In safe mode, rating an image questionable or explicit takes it out of the grid straight away (#18).

### Fixed

- An import from folders, a pass of indexing, a Tidy, Undo the last Tidy or Keep sorted that fails partway says so in the top bar and on the libraries page, with a way to try again, rather than only in the log (#53).

## [0.6.1] - 2026-12-21

### Fixed

- Tidy and Keep sorted put an image whose series implies another series (`final_fantasy_vii` → `final_fantasy`) in its series' folder, rather than `unsorted` as a crossover, and the same for a character implying another character (#77).
- Tidy's summary no longer lists a folder as renamed when it stays another tag's folder (#77).

## [0.6.0] - 2026-12-21

### Added

- Tidy, in a library's settings, moves every archived image's files into its series' and character's folder, or `unsorted`, after a summary of what it would do, including the folders it would rename after their tags, each with Keep this name to keep it. Undo the last Tidy puts it all back (#12).
- Keep sorted, on from each Tidy until an import from folders, moves an archived image into its place a few seconds after it's archived or its series or character changes (#12).
- A library's folder levels can be changed in its settings, beside its categories, which each say the folders they name (#72).
- A fallback category, such as artist, puts an archived image with no other place into its tag's top-level folder rather than `unsorted` (#72).
- Duplicates, in a library's settings beside its unreadable files, lists each image saved more than once with its files side by side and one suggested to keep (#13).
- Keep one of a duplicate's files and send the rest to the trash, keep them all, or keep the suggested file of every duplicate at once (#13).
- `duplicates` in a search finds images with more than one file (#13).

### Changed

- Importing from folders suggests no tag for `unsorted`, Tidy's folder for images with no other place (#12).
- A library's settings put Import from folders, Tidy and Keep sorted in one Folders card, after Folder levels, with Ratings first (#72).
- Import from folders and Unreadable files, opened from a library's settings, go back to them rather than the library (#13).
- The settings' Unreadable files card is now Files, with Duplicates in it, and its rows and Import from folders open their pages with a button that says Open (#13).

## [0.5.0] - 2026-12-20

### Added

- Triage: go through the images the grid shows one at a time from the keyboard, archiving, deleting, tagging and rating each, from the Triage button above it (#9).
- Presets put up to nine of a library's tags on the number keys in triage, each key putting its tag on the image or taking it off (#9).
- Triage copies the previous image's tags and rating with one key, and shows the tags typed recently to add with a click (#9).
- Undo in triage takes back an archive or a delete too, bringing a deleted image back from the trash with its tags and rating (#9).
- Buckets: sort the images the grid shows into up to nine tags with the number keys, one image at a time, from the Buckets button above it, archiving each as it's sorted unless that's turned off (#10).
- A library keeps its buckets, so the last set is offered again the next time (#10).
- Tag many images at once: a panel beside the grid shows the selected images' tags with how many have each, and adds and removes tags, rates, archives, moves to the inbox and deletes them all together (#11).
- Select images in the grid by dragging a box over them, and select every image the search matches, loaded or not, with Select all (#11).
- Ctrl+Z in the grid undoes the last change made to the selected images, and a change to more than 100 images asks first (#11).
- Drag selected images out of the grid to copy their files elsewhere, such as into a file manager (#11).

### Changed

- The viewer rates with G, S, Q and E (general to explicit), as triage and buckets do, and the same rating's key again clears the rating, which `0` did before (#9, #10).

### Fixed

- Delete buttons, the count of unreadable files and error messages are easier to read, in a slightly lighter red on a fainter tint (#66).
- When none of the images or files chosen could be deleted or brought back, the message says so, rather than reading as though only some of them were kept (#65).
- Deleting the same images twice at once, as a fast double-click on Delete can, no longer leaves Ctrl+Z unable to bring some of them back (#64).
- The ring around a selected image in the grid, and around one reached with Tab, shows over its thumbnail, rather than being hidden behind it wherever the picture reaches the tile's edge (#11).
- Taking a tag off with the keyboard moves the focus to the next tag, rather than losing it (#11).
- Shift+click in the grid with nothing to extend from adds the image clicked, rather than taking it off when every image was selected (#11).
- An image opened from a tag's page steps through the tag's images, rather than the whole library's (#59).
- Holding a key down in the viewer archives the image, or shows the panel, once, rather than again with every repeat of the key (#10).
- Shift+Tab in the viewer stays in it, rather than reaching the page behind it (#10).
- Holding Backspace to clear a tag being typed stops when the field is empty, rather than going on to take the image's tags off (#10).
- Undoing a tag taken off in the viewer puts it back under its new name when it was renamed since, rather than making a tag with the old one (#9).

## [0.4.0] - 2026-12-19

### Added

- Import from folders: tag a library's images from the folders they're in, after reviewing what each folder gives, when a library with folders and no tags is added or from its settings (#8).
- Choose a library's folder levels, the categories its folders name, such as series then character (#8).
- A new file saved into a folder whose other images all share tags gets those tags (#8).
- The top bar and the libraries page show the progress of importing from folders (#8).

### Changed

- The viewer's implied tags take one line each, with an icon in place of the × that says what implies them when hovered or reached with Tab (#51).
- The grid marks an image that's archived or was deleted before with an icon, saying which in a tooltip, rather than words over the image (#52).
- A tag's Add a parent and Add a child fields no longer suggest the tag itself, tags already linked to it, or tags that would make a loop (#56).

### Fixed

- Enter in the tag field adds the tag typed, and in the search box runs the search typed, rather than a suggestion highlighted earlier; a suggestion is picked with Enter after moving to it with the arrow keys, or by clicking it (#49).

## [0.3.0] - 2026-12-18

### Added

- Choose a library's folder in the desktop's own folder picker, from Choose… in the add library dialog, rather than typing its path (#38).
- Tags, each in a category (artist, series, character, general or meta) with its own colour, with aliases that stand for them and implications that bring other tags with them (#6).
- Tag an image from the viewer's panel as you type, with suggestions, and give it a rating, from the keys too: `T` for the tag field, `1`–`4` and `0` for the rating, and `Ctrl+Z` to undo (#6).
- A library's tags page lists its tags with how many images have each, and a tag's page renames it, changes its category, description, aliases and implications, shows its newest images, and deletes it (#6).
- Renaming a tag to one that already exists merges the two, after asking (#6).
- Make a tag from the tags page, in the category it belongs in, before tagging anything with it (#6).
- Each library has tag categories of its own, starting with Danbooru's five: add, rename, recolour and reorder them, give them prefixes, choose the default and delete them, moving their tags, from the library's settings (#39).
- Turn a library's ratings off from its settings, for images where general to explicit means nothing; its images keep the ratings they had for when they're turned back on (#39).
- Installing kura as an app from the browser gives it kura's name and mark, in a window the colour of its pages (#36).
- A library's unreadable files have a page of their own, where each can be shown in its folder, deleted to the trash, ignored until it changes, or tried again, such as after installing ffmpeg (#41).
- Search a library from the box above its grid with Danbooru-style searches of its tags, ratings, types, sizes, folders and more (#7).
- The search box suggests tags and terms as you type, and offers your last 10 searches when it's empty (#7).
- The search is in the library's address, so Back goes to the search before and the viewer's arrows step through what it found (#7).
- Clicking a tag anywhere searches for it, and the pencil beside it opens its page (#7).
- Safe mode, a switch in the top bar that's on to start with, hides questionable and explicit images (#7).
- The grid can be sorted by most tags (#7).

### Changed

- The viewer fits the image again with `F` rather than `0`, which now makes an image unrated (#6).
- A library's page links to its unreadable files from its header, with how many there are, rather than listing them above the grid, and shows nothing about them once they're all dealt with (#41).

### Fixed

- A new release's icon shows straight away, rather than the browser keeping the last one's (#36).

## [0.2.0] - 2026-12-18

### Added

- Add a folder as a library, and kura indexes every image, animation and video in it (#3).
- Remove a library from kura, after confirming, without losing what kura knows about it: adding the folder again picks it up (#3, #32).
- kura keeps each library up to date as files are added, moved or deleted, and lists the files it can't read (#3).
- A library whose folder or disk has gone says so, and opens again once it's back (#3).
- A library's page shows its images newest first, and the top bar switches between libraries and shows indexing progress (#3).
- Indexing waits while `KURA_PAUSE_COMMAND` says to, like deploys (#3).
- kura snapshots each library's database every day, keeping the last 14, and before an upgrade changes it, keeping the last 3 (#5).
- A library's settings page lists its snapshots, even while the library is unavailable, and says when a day's snapshot couldn't be made (#5).
- A library's grid scrolls through all its images, sorted and filtered how you choose, at three thumbnail sizes (#4).
- Select images in the grid to archive them, move them to the inbox or delete them (#4).
- A viewer shows an image at its own address, zooms and pans, plays videos, shows its details, and goes through the grid with the arrow keys (#4).
- Deleting an image sends its files to the trash, and if it comes back it's marked as deleted before (#4).
- Show in folder opens the file manager at an image's file (#4).
- The viewer's info panel shows an image's aspect ratio (#28).

### Changed

- kura's mark is now the kanji 蔵, shown in the top bar and the browser tab, and its colour is a pastel red instead of pink (#23).

## [0.1.0] - 2026-12-17

### Added

- kura's first page, served with its API by one app on `127.0.0.1`, showing the version in the top bar (#1).
- `deploy/deploy.sh install` installs kura as a user service that deploys each new commit on `main` by itself, with `rollback` to go back a release (#2).

[Unreleased]: https://github.com/lavaskin/kura/compare/v0.13.0...dev
[0.13.0]: https://github.com/lavaskin/kura/compare/v0.12.1...v0.13.0
[0.12.1]: https://github.com/lavaskin/kura/compare/v0.12.0...v0.12.1
[0.12.0]: https://github.com/lavaskin/kura/compare/v0.11.0...v0.12.0
[0.11.0]: https://github.com/lavaskin/kura/compare/v0.10.0...v0.11.0
[0.10.0]: https://github.com/lavaskin/kura/compare/v0.9.1...v0.10.0
[0.9.1]: https://github.com/lavaskin/kura/compare/v0.9.0...v0.9.1
[0.9.0]: https://github.com/lavaskin/kura/compare/v0.8.0...v0.9.0
[0.8.0]: https://github.com/lavaskin/kura/compare/v0.7.0...v0.8.0
[0.7.0]: https://github.com/lavaskin/kura/compare/v0.6.1...v0.7.0
[0.6.1]: https://github.com/lavaskin/kura/compare/v0.6.0...v0.6.1
[0.6.0]: https://github.com/lavaskin/kura/compare/v0.5.0...v0.6.0
[0.5.0]: https://github.com/lavaskin/kura/compare/v0.4.0...v0.5.0
[0.4.0]: https://github.com/lavaskin/kura/compare/v0.3.0...v0.4.0
[0.3.0]: https://github.com/lavaskin/kura/compare/v0.2.0...v0.3.0
[0.2.0]: https://github.com/lavaskin/kura/compare/v0.1.0...v0.2.0
[0.1.0]: https://github.com/lavaskin/kura/releases/tag/v0.1.0
