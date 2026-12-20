# Architecture decision records

Why the code is the way it is, wherever the obvious way would be wrong: library quirks worked around on purpose, how the app is put together, security reasons. The code has no comments ([0001](0001-no-code-comments.md)), so a decision like that is written here, in the ADR for its topic, before anyone "fixes" the code.

| ADR | Covers |
|---|---|
| [0001](0001-no-code-comments.md) | No code comments, the two comment checks, and what takes a comment's place |
| [0002](0002-one-app-on-the-machine.md) | One app serving the site and the API, on the machine with the images, with no accounts, and which of its files the browser keeps |
| [0003](0003-design-system-and-theme.md) | The theme without Tailwind's palette, the type scale, kura's mark and the installed app's icons, and the design system check |
| [0004](0004-spartan-ui.md) | spartan/ui rather than PrimeNG, and how its helm components are kept |
| [0005](0005-testing.md) | End-to-end tests against the real app, integration tests against real files, and the few unit tests |
| [0006](0006-ci-and-releasing.md) | The CI, Release and Link ticket workflows |
| [0007](0007-api-errors.md) | How every API error gets an `{ "error": "..." }` body |
| [0008](0008-deploying.md) | The machine deploying `main` by itself: user units, release folders, the health check, held commits, and the script's traps |
| [0009](0009-libraries-and-indexing.md) | Libraries and their `.kura` folders, a list in a query as one parameter, snapshots of their databases, the list of libraries, choosing a folder in the desktop's picker, indexing and the watcher, thumbnails, unreadable files, ignoring them, trying them again and deleting them, background threads and the pause command, memory, and the events stream |
| [0010](0010-browsing-and-deleting.md) | The grid's sorting, cursor and random order, its address, the viewer over it, virtualising it, its tiles' rings over their thumbnails, new images joining it, deleting to the trash, deleted images remembered, bringing a deleted image back, serving originals, showing a file in its folder, and the info panel's aspect ratio |
| [0011](0011-tags.md) | Implied tags stored on each image and recomputed, refusing to remove an implied tag, the focus moving to the next tag's × when one is taken off, no loops, the parent and child fields' suggestions, tag names, each library's categories and their prefixes, the site keeping a library's categories, turning ratings off, merging, counts, transactions, addressing tags by id, the viewer's, triage's and buckets' undo, the tag field clearing itself, and Enter taking only a suggestion arrowed to |
| [0012](0012-search.md) | The API reading searches, refusing terms that name nothing, tags, aliases and wildcards, names searches reserve, folders, `order:` and the sort menu, searches in the history, safe mode, recent searches, and the search box's autocomplete |
| [0013](0013-importing-folders.md) | Importing folders once rather than keeping rules, keeping the last import's choices, how a folder adds up the folders above it, no folder names in the code, repeated names, the suggestions, the API reviewing the choices, the folders read from the disk, importing in batches until indexing has caught up, new files taking their neighbours' tags, folder levels, the grid loading again, and when the review comes |
| [0014](0014-triage.md) | Triage and buckets as pages of their own sharing the viewer's pieces and one screen, going through what the grid's filter shows when there's no search, what's left counted from the image shown and what's done by image, ← following the search's order, copying from the image shown before, ratings on G, S, Q and E and the number keys read by the key pressed, Enter and Space on a button reached with Tab and a click giving the focus back, the focus trapped on the screen itself, a clicked video giving the focus back and showing no menu, keys dropped while the next image loads but for Ctrl+Z and a key held down acting once, presets, buckets kept in order with keys that close up and taken off by their tag, a bucket's key as one change and its counts, and the equal slots of the bar of tags on the number keys |
| [0015](0015-editing-many-images.md) | Editing many images from the grid: the panel always beside it, Select all keeping its place, choosing them by ids or by the search pinned to the newest image, one request per change saying what it changed, a tag added to many given to each without it given, what's selected counted by the API and big changes decided on the current count, box selection from the grid's layout, a drag from a selected tile dragging the files out, Select all until an image is left out, a new sort keeping the selection, the focus staying in the panel, the grid's own undo per library, and the rating following the one pressed |

## Writing one

- **Add to the ADR for the topic** when there is one: a new section, headed with the decision in a short sentence. Start a new numbered ADR (`NNNN-topic.md`, the next number) only for a topic none covers, and add it to the table above.
- **A section says the decision and why,** in plain sentences that stand alone without the code beside them, then the files and symbols it's about: `path/to/file.ts` (`symbol`).
- **Only what's not obvious from the code,** and nothing `AGENTS.md`, [design.md](../design.md) or [testing.md](../testing.md) already says.
- **How things are now,** not their history. When a decision changes, rewrite its section; when its code goes, delete it.
