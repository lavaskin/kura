# 0014: Triage

Triage goes through a search one image at a time from the keyboard: Enter archives, Delete sends to the trash, the number keys toggle presets, and Ctrl+Z undoes any of it. How it's laid out is in [architecture.md](../architecture.md#triage).

## Triage is a page of its own, not the viewer over the grid

Triage is its own route rather than a child of the library's page like the viewer ([0010](0010-browsing-and-deleting.md)), since its search isn't the grid's: with none, it's the inbox oldest first, and a child route shares the grid's address, so the grid underneath would load that search too and still be showing it once triage closed. The Triage button passes on the grid's search and filters as they are, and Esc goes back in the history when triage was opened from the grid (as the viewer does), so the grid comes back with its own. The grid's page is made again on the way back, so it loads what triage changed rather than being kept up to date while hidden. What triage has in common with the viewer is the viewer's own pieces rather than copies: the image area with its zoom and its previous and next (`ImageStage`), the tag editor, the undo, and the list of keys at the bottom of the side panel (`KeyList`). `src/app/pages/triage/triage.page.ts` (`query`, `close`), `src/app/pages/library/grid-toolbar.html`, `src/app/pages/image/image-stage.ts`

## What's left is counted from the image shown, and the end offers the top again

"Left" is the image shown and the ones after it in the search's order (`remaining` in the image's details, counted only when asked for, so the viewer's steps cost what they did), not every image the search matches. The two are the same for the inbox, which archived images leave, but a search that keeps matching an image once it's archived (`hu_tao`) would otherwise never count down. For the same reason, reaching the end of the search doesn't mean nothing's left: images skipped with →, or that still match once archived, are before it. Triage asks for the search's first image when it reaches the end, says the search is done when there's none, and otherwise offers to start from the top. `api/Kura/Libraries/ImageService.cs` (`DetailsAsync`), `src/app/pages/triage/triage.page.ts` (`moveOn`)

## Copying takes the image shown before, not the one before in the order

`c` copies the tags and rating of the image triage showed before this one, as it was when triage left it, since archiving it takes it out of the inbox: the previous image in the inbox's order is one from before it, or none. Only the tags given to it are copied (implied ones come with them) and its rating only when it has one, so copying from an unrated image doesn't take a rating away. A copy is one change for Ctrl+Z, as it was one key. `src/app/pages/triage/triage.page.ts` (`copyPrevious`, `leave`), `src/app/pages/image/image-edits.ts` (`copy`)

## The number keys are read by the key pressed, so Shift rates whatever it types

Presets are on 1 to 9 and ratings on Shift with 1 to 4 (0 for unrated), and a number key is read by which key it is (`code`, `Digit4`) rather than what it types (`key`): Shift+4 types `$` on a US keyboard, `4` on a French one, where the unshifted key types `'`. Reading `key` alone would make Shift+4 toggle preset 4 on one layout and do nothing on another. A number key that means nothing as pressed (Shift with 5 to 9) is taken as what it types, so `/` still adds a tag where the layout puts it on Shift+7. `src/app/pages/triage/triage-keys.ts` (`triageAction`)

## Keys pressed while the next image loads are dropped

Enter, Delete, the arrows, the presets and a tag typed do nothing between leaving one image and showing the next, rather than waiting for it: they'd be acting on an image nobody has seen yet, and an Enter pressed twice by mistake would archive two. Moving between images on this machine takes tens of milliseconds, so it's never a wait anyone notices. The buttons aren't disabled for it, since they'd flicker at every step. `src/app/pages/triage/triage.page.ts` (`moving`)

## Presets are the library's, one key to a tag, and follow their tag

Presets are a table in the library's database (`triage_preset`), so they travel with its folder and its tags, and refer to their tag by id, so a renamed tag keeps its key and a deleted one leaves it empty. A tag is on one key at most: putting it on another moves it, since two keys toggling the same tag would undo each other. Merging a tag moves its key to the tag it's merged into, unless that one already has a key of its own. A preset, a recent tag and a copy add their tags to the image by id (`tagId`), so a tag renamed in another tab since triage loaded isn't made again under its old name. Pressing a preset whose tag the image only has implied gives it by hand, which a second press takes away again ([0011](0011-tags.md)). `api/Kura/Tags/PresetService.cs`, `api/Kura/Tags/TagService.cs` (`MergeAsync`), `api/Kura/Tags/ImageTagService.cs` (`AddAsync`), `src/app/pages/triage/presets-dialog.ts`

## The presets bar is equal slots that shorten names, rather than scrolling

The presets along the bottom aren't in a box that scrolls: spartan's buttons move down a pixel while pressed (`active:translate-y-px`), and a box that scrolls sideways scrolls up and down too, so a preset clicked with the mouse poked out of it and flashed a scrollbar that shifted the bar. They're slots of one width instead, sharing the bar up to a cap each, like a row of keys, so a preset stays where it is whatever the others are called; shrinking each to its name instead squeezed short names to nothing next to long ones. Only the name shortens, with an ellipsis, and a tooltip shows it in full while it's shortened, measured as the pointer or focus arrives since the width depends on the window and the other presets. The check that marks a preset on sits at the slot's right edge and always takes its room, hidden while it's off, so turning a preset on doesn't move anything. `src/app/pages/triage/presets-bar.ts`
