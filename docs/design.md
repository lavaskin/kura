# Design

kura is a tool for looking at a lot of images fast, so the UI stays out of their way: dark, quiet, and built from the same few pieces everywhere, saying each thing one way. Keep new UI and its words to these rules. Why the theme is built the way it is: [ADR 0003](adr/0003-design-system-and-theme.md); why spartan/ui: [ADR 0004](adr/0004-spartan-ui.md).

- [Tailwind first](#tailwind-first)
- [The theme](#the-theme)
- [Type](#type)
- [Spacing and layout](#spacing-and-layout)
- [Phones](#phones)
- [Colour](#colour)
- [Components](#components)
- [Focus](#focus)
- [Empty states and loading](#empty-states-and-loading)
- [Wording](#wording)
- [What CI checks](#what-ci-checks)

## Tailwind first

Custom CSS only where Tailwind has no way to say it. An element's layout and look are utilities in its template, not a rule in a stylesheet, so one file says how it's laid out.

- **Counts as Tailwind:** named utilities, the [theme's](#the-theme) colours and sizes, Tailwind's own variants (`sm:`, `hover:`, `focus-visible:`, `group-hover:`, `data-open:` and the rest), and the short form for a CSS variable (`w-(--thumb-size)`).
- **Doesn't count:** bracket values (`w-[0.6rem]`, `grid-cols-[1fr_8rem]`) and bracket selectors (`[&_img]:rounded-md`, `data-[state=open]:`). Anything that needs one goes in the component's stylesheet, as a rule.
- **A host's utilities** go in its `host: { class: '…' }`, and ones that follow an input in `'[class]'`.
- **Repeats:** write the utilities out each time within a template. Where the same markup and styles repeat across components, make a component. No `@apply`.
- **A stylesheet rule that has to stay** although it's only plain layout and text says why in a comment over it: `/* Not Tailwind: <why> */`.
- **No `style` attributes.** A value that changes is a `[style.x]` binding.

## The theme

The theme is `src/theme.css` (sizes) and the tokens in `src/styles.css` (colours), mapped to Tailwind by spartan's preset. **Tailwind's own colour palette and text sizes are taken out of the theme,** so `bg-red-500` or `text-2xl` makes nothing at all, and `npm run check:css` fails on them.

| Token | Utility | For |
|---|---|---|
| `--background` | `bg-background` | The page |
| `--foreground` | `text-foreground` | Text |
| `--card` | `bg-card` | Panels and cards, a step lighter than the page |
| `--popover` | `bg-popover` | Menus, popovers and dialogs, a step lighter than a card |
| `--muted` | `bg-muted` | Quiet surfaces: a placeholder, a chip, an icon's tile |
| `--muted-foreground` | `text-muted-foreground` | Secondary text: hints, counts, the version |
| `--primary` | `bg-primary`, `text-primary` | kura's pastel red: see [Colour](#colour) |
| `--secondary`, `--accent` | `bg-secondary`, `bg-accent` | spartan's own: a secondary button, a hovered row |
| `--destructive` | `text-destructive`, `bg-destructive` | Errors and deleting |
| `--border` | `border` (any side) | Every border and divider |
| `--input` | `border-input`, `bg-input` | Form fields |
| `--ring` | `ring-ring` | Focus rings |
| `--radius` | `rounded-sm` to `rounded-4xl` | Corners, each a step of `--radius` |
| `--tag-orange` and the other nine tag colours | `text-tag-orange`, `bg-tag-orange`, … | A tag's name, and its colour's swatch: see [Colour](#colour) |

`text-*-foreground` goes with its `bg-*` (`bg-primary text-primary-foreground`).

## Type

| Size | For |
|---|---|
| `text-xs` (0.75rem) | Counts, metadata, the version, keyboard hints |
| `text-sm` (0.875rem) | Most UI: buttons, fields, menus, lists, descriptions |
| `text-base` (1rem) | Reading text: a dialog's message, a long description. Semibold, a section card's heading, and a section's heading beside section cards |
| `text-lg` (1.125rem) | Empty states' and dialogs' titles |
| `text-title` (1.5rem) | A page's title |

No other sizes, and no bracket ones. Weights: 400 for text, 500 for spartan's titles and buttons, 600 for emphasis. kura has no wordmark: the top bar shows its mark instead ([Spacing and layout](#spacing-and-layout)).

## Spacing and layout

- **The top bar** is `h-14`, with `px-4` and a bottom border, on every page. At its left is kura's mark as the link home: a Japanese storehouse (a *kura*) in dark red on a pastel red tile, with ク, the katakana for "ku", cut out of it, `public/favicon.svg` (the tab's icon too, through the manifest the installed app's, and as a PNG the icon of a favorite or the home screen on an iPhone) at `size-8`, with `alt="kura"`.
- **A library's grid fills the page below its toolbar and scrolls by itself,** so the page's title and the toolbar stay in view. The window doesn't scroll: `main` does, for pages taller than it.
- **The viewer, triage and buckets cover the whole window,** top bar included, each with a bar of its own the same height: the way back to the grid at its left, then its title in `text-sm` (the image's file name, or Triage or Buckets beside it), the image's actions at its right, and a panel down the right side. The title is the bar's size rather than `text-title`, since the bar is all the page has above its image: triage's and buckets' is still their page's `h1`, and the viewer's an `h2` over the grid's page.
- **The viewer's controls can hide:** with Auto-hide controls on (beside Info), the image fills the window and the bar, the info panel and a set's strip are drawn over it, the bar and panel on the page's background a little see-through (`bg-background/80` and `/90`). After 3 seconds with nothing touched, they and the ← and → buttons fade out together (`duration-200`, at once with reduced motion) and the pointer hides over the image. Moving the pointer, clicking, the wheel, a key that changes the image and Tab bring them back; stepping and zooming from the keyboard don't. The pointer over them, the keyboard's focus in them, a dialog, an error, or an image still loading or whose file can't be shown keeps them showing. While they're hidden they can't be clicked, so a click wakes them rather than pressing a button no one can see.
- **A library's selection panel** is always down the right side of its page, beside the grid and as wide as the viewer's, with the page's title, search and toolbar beside it rather than over it. While no image is selected it says how to select them, so selecting one never moves the grid. Its heading says how many are selected, none included, with Select all under it in the same place either way, which says All N selected there once they are, and holds its room with a placeholder while it counts, so nothing moves under the pointer.
- **Spacing is Tailwind's scale** (`gap-2`, `p-4`): no bracket sizes. Between blocks on a page, `gap-6`; inside a panel, `gap-4`; between a label and its field, `gap-2`.
- **kura is built for a desktop window 1,280px wide and up,** and nothing scrolls sideways at that width. Below Tailwind's `md` (768px) is phone width, where the libraries page, a library's grid and the viewer have a layout of their own ([Phones](#phones)). Widths between the two aren't designed for.

## Phones

Phone width is below `md` (768px) on any device, the PC's own window included, so it can be built and tried at that width on the PC. Only the libraries page, a library's grid and the viewer have a phone layout; every other page is as it is on the desktop. Tailwind's `max-md:` variant says what changes in a template, and `PhoneWidth` (`src/app/shared/phone-width.ts`) says it in code, for a control's size and for what the page does.

- **No editing at phone width,** even on the PC: the selection panel is left out, with box selection, dropping files and the grid's editing keys. Editing needs the room. A selection made at desktop width isn't marked on the tiles there, since nothing can act on it, and is marked again once the window is wide again. The viewer's info still shows the PC's editor.
- **The top bar is one row:** kura's mark, the library switcher (its name shortened to fit), background progress as a bar alone (its words still its label), any failure in one shortened line, safe mode's switch (hidden in libraries with ratings off), and Sign out as an icon on another device. The version is left out.
- **The libraries page is one column of libraries,** each row's name and path shortened rather than pushing Remove off the screen, and its progress on a line of its own.
- **A library's page** leaves out the desktop's header (the top bar already names the library, and its actions are desktop-only), starting straight with the page-wide search box. The toolbar below it is the sort menu (and Reshuffle), a Filter menu holding the media types and inbox or archived, and the thumbnail size, small or large. Triage and Buckets are left out. The toolbar scrolls away with the grid, while the search box stays at the top and Back to the top fades in beside it once the grid is scrolled down: scrolled down, it's the search that's still wanted.
- **The grid has 3 columns, 4 from 600px,** or with large thumbnails 2, 3 from 600px, filling the width with the same gap. The phone's size is kept apart from the desktop's. A tap opens the viewer.
- **The viewer fills the screen** with the image, under a bar holding the way back, the image's position ("12 of 340", when the grid has every tile loaded) and Info. A tap on the left or right quarter of the screen steps back or forward, zoomed or not, and a tap between them hides the bar (and a set's strip along the bottom), and another brings it back. Info opens a sheet from the bottom (spartan's sheet) with a grab handle and the image's file name over its tags and info, the editor's on the PC and the view-only one on another device; swiping down from the header or the top of its body closes it, as its × button does. Keyboard hints are left out.
- **An icon button there has no tooltip,** since nothing hovers on a phone: its label (`aria-label`) is its name.
- **Anything tapped is at least 40px tall:** spartan's `lg` sizes (`size="lg"`, `icon-lg`) where the desktop uses `sm`, `icon` or smaller, never one-off values. A button gives its desktop size to `PhoneWidth`'s `buttonSize` (`[size]="buttonSize('sm')"`), which swaps it for the `lg` one at phone width. Spartan's menu items, the autocomplete's items and its fields have no size of their own, so their files in `src/app/ui/` make them 40px tall at phone width ([ADR 0004](adr/0004-spartan-ui.md)).

## Colour

Colour only where it means something.

- **Primary (pastel red) is for what you can click as the main action and what's selected or in progress:** the main button on a page or dialog, a selected image or tag, a progress bar, the focus ring.
- **Destructive (a strong red) is the only status colour:** errors, and actions that delete. It's deeper and more saturated than primary, so a main button and a delete button are told apart at a glance.
- **Everything else is the surfaces and text above,** greys with primary's hue at a very low chroma, so they read as a warm charcoal beside it rather than a blue-grey. No decorative tints, gradients or per-card colours.
- **A tag's name is in its category's colour** wherever a tag shows (`TagLink`, `TagPageLink`, a tag's page title, the tag field's suggestions), and so is a category's name where one is chosen and its prefixes in the library's settings, and nothing else. Each category has one of ten colours, tokens named for the colour rather than a category, so a library's categories choose from a set that's known to stay readable, and two can share one. They're pastels at primary's lightness with no red among them, so none is read as primary or destructive. The text class for each is in `COLOUR_TEXT` and its swatch's, where a colour is chosen, in `COLOUR_SWATCHES` (`src/app/shared/tags.ts`), since Tailwind only finds class names written out in full. Danbooru's five start in Danbooru's colours, but artist is orange rather than red.

  | Colour | Utility | Danbooru's five start with |
  |---|---|---|
  | Orange | `text-tag-orange` | artist |
  | Yellow | `text-tag-yellow` | meta |
  | Lime | `text-tag-lime` | |
  | Green | `text-tag-green` | character |
  | Teal | `text-tag-teal` | |
  | Cyan | `text-tag-cyan` | |
  | Blue | `text-tag-blue` | general |
  | Indigo | `text-tag-indigo` | |
  | Purple | `text-tag-purple` | series |
  | Pink | `text-tag-pink` | |
- **Contrast:** text in primary keeps at least 4.5:1 on the page and on a card, and so does `primary-foreground` on primary. Text in destructive keeps it on the page, a card, a popover and `muted`, and on its own tint over the first three, at rest and hovered: a delete button and the destructive badge show it on `bg-destructive/10`, and `/15` hovered. Every tag colour keeps it on the page, a card, a popover and `muted` (a hovered row), since a tag's name shows on all four. Check a new value against each surface it's shown on.

## Components

- **spartan/ui** gives the components: its brain primitives from npm, and its helm components (their styles) copied into `src/app/ui/`, one folder each, imported as `@spartan-ng/helm/<name>`. Add one with its CLI (`docs/adr/0004-spartan-ui.md` says how), then delete any comments it came with.
- **Use helm components as they come:** a `variant` and `size` from their own inputs, never classes that restyle them one by one. A change to how one looks everywhere is a change to its file in `src/app/ui/`.
- **The rules on this page are for kura's own templates.** `src/app/ui/` is spartan's code, with its own bracket values and selectors, and the checks skip it.
- **Shared components** (`src/app/components/`), used rather than a hand-built copy:
  - `EmptyState`: an icon, a title and a description in the middle of the page, with any actions projected under them. Every empty page and "nothing here" state uses it. Its title is the page's `h1`, or an `h2` (`[level]="2"`) when it's part of a page that has its own title.
  - `LoadError`: an `EmptyState` saying what couldn't load, with the API's message and a Try again button. Every load that can fail shows it, with `(retry)` loading again, and takes the same `[level]`, except where there's no room for one.
  - `LoadErrorLine`: the same in a line, for a bar, a panel's count or a dialog's list too small to hold a `LoadError` (triage's presets, the buckets, Select all, the import's review after a change): what couldn't load, the API's message, and Try again. `shortened` keeps it to one line in a bar. A dialog, and the import's review, move the focus back to Try again when that fails too, and the review moves it to Import when it works.
  - `TagLink`: a tag's name in its category's colour, linking to a search of its library for it (in the grid's sort and filters when it's given them, as the viewer does), and a pencil linking to its page. Every tag listed is one, except in lists for managing tags, which use `TagPageLink` and `TagImagesLink`, and where tags are chosen before they're given (the import's review, and the Add files dialog's tags), which may not exist yet and which leaving would lose the choices made: there, `TypedTagName` shows a tag's name in its category's colour, marked new when kura will make it.
  - `TagPageLink` and `TagImagesLink`: a tag's name in its category's colour, linking to its page, and how many images it has, linking to a search for them (plain text for a tag with none). Every list for managing tags (the tags page, a tag's parents and children) uses the two.
  - `TagField`: a field that adds a tag as you type, with suggestions from the library's tags and their aliases. Suggestions that couldn't load say so in their place, here and in the search box, with no Try again, since typing on asks again. Every place a tag is typed uses it.
  - `CategoryPicker`: a button showing the category chosen, in its colour, that opens a menu of the library's categories, each in its colour. Every place a tag's category is chosen uses it, and one where it can be none too (a library's fallback category) gives it `none`, the label of a choice at the top of its menu. Categories are chosen from menus, the tags page's filter too (a menu of checkboxes), never a toggle group: a library can have any number of them, and a toggle group's joined buttons break apart when they wrap onto a second line.
  - `FolderLevels`: a library's folder levels, top level first, each a `CategoryPicker` with its ×, Add a level, whether they belong to each other, and its fallback category with `withFallback`, with what's projected under them. The import's review and the library's settings both use it, and both give it the fallback category, which Add a level skips.
  - `LibraryFallback`: what a library's page shows while its library isn't there: placeholders while the list of libraries loads, then "Library not found" or a `LoadError`. Every page under `/libraries/{id}` uses it in the branch where its library is missing (`grid` for the library's own page, whose placeholders are its grid's).
  - `KeyList`: a screen's keys and what each does, under a Keys heading at the bottom of its side panel. Every screen with keys of its own lists them with it, always in view, rather than behind a button or a dialog.
  - `ImageStage`: one image or video filling the room beside its side panel, zoomed and panned, with previous and next at its sides and the images either side loaded ahead, and what's projected into it shown while there's no image (a placeholder, an error, the end of the search). Every screen showing one image at a time (the viewer, triage, buckets) uses it.
  - `QueueEnd`: the end of a search gone through one image at a time: all done, or the last image with Start from the top. Every screen that goes through a search (triage, buckets) shows it.
  - `QueueScreen`: a screen that goes through a search one image at a time: its bar (the way back, its title, the count done and left, its own buttons and Delete), the `ImageStage` with its `QueueEnd`, and the side panel of the `TagEditor` and `KeyList`, with the screen's `TagKeysBar` along the bottom. Every screen that goes through a search (triage, buckets) is one.
  - `TagEditor`: an image's rating, then the tag field and its tags by category, so the rating is in view however many tags there are, with anything projected into it under the field (triage's recent tags). Every screen that tags one image uses it.
  - `ImageSuggestionsPanel` (`kura-image-suggestions`): an image's suggestions as chips, by category, with Add all, Add existing tags (disabled when none of them are the library's, and left out in a library that suggests only existing tags, where Add all adds the same tags, with the rating) and Dismiss all, in a collapsible headed Suggestions with how many are waiting in a badge. It's closed to start with, and stays as it was left from image to image. Every `TagEditor` has it projected into it, after the image's tags. It hides in a library with suggestions off.
  - `CategoryTags`: a category's heading and its tags, each a `CategoryTag` (`li[kura-category-tag]`): its `TagLink`, what's projected beside it (its count, and the selection panel's +), and its × or, for a tag another of the image's tags implies, given itself or not, its `ImpliedMark`. Every list of an image's or images' tags by category (the `TagEditor`, the selection panel) uses it, inside `RemovalFocus`, given the list's tag field, which moves the focus to the next tag's × when one is used.
  - `ImpliedMark`: the icon in a tag's ×'s place for a tag that's implied (in the selection panel, on every selected image that has it), even one that's given too, saying what implies it in a tooltip, reached with Tab. Every list of an image's or images' tags uses it, through `CategoryTag`.
  - `RatingPicker`: the Rating heading and its toggle group, one rating pressed or none, pressing the one pressed clearing it. Every place one image or many are rated uses it.
  - `TagKeysBar`: the tags on the number keys along the bottom of a screen, in equal slots, each with its key and a check while the image has its tag, and a bucket's count, with the button that edits them. Every screen with tags on its number keys (triage's presets, buckets) uses it.
  - `SafeThumbnail`: a thumbnail that safe mode can blur, filling the box it's in: blurred (`blur-md`) under a `SafeModeCover` when `[hidden]`, with ", hidden by safe mode" after its `[name]` (or no alt text without one, where its control is labelled already, as in a set's strip). Every thumbnail of an image safe mode hides shown outside a list that leaves them out (a set's strip in the viewer, the Duplicates page) is one.
  - `SafeModeCover`: the eye-off mark over an image that safe mode blurs. A `SafeThumbnail` has one, and an image shown larger (a similar pair overlaid) puts it over itself, blurred with `blur-xl`, its name followed by ", hidden by safe mode" too (`hiddenName`).
  - `SetBadge`: the layers badge in a corner of a set's tile, with how many images the tile stands for, or the icon alone for one. Every list of the grid's tiles (the grid, a tag's page) uses it.
  - `RemovableChip`: a bordered chip (`li[kura-removable-chip]`) with what's projected into it and an × that removes it, labelled with `[removeLabel]`. Every list of short things removed one at a time (a tag's aliases, a category's prefixes, a folder's tags in the import's review, an image's suggestions) uses it.
  - `SectionCard`: a page's section in a card (`section[kura-section-card]`): its heading (an `h2`) and a short description in a tinted band across the top, and what's projected into it below. Every headed card on a page (the library's settings, the import's review, a tag's page) uses it. `cardAction` marks what goes at the header's right (the switch that turns the section on and off, labelled by `headingId` and described by `descriptionId`), and `cardError` an error under the header's words. `headerOnly` leaves out the body and the tint, for a section that's a single switch (Ratings) or is turned off (Suggestions). The header's border separates it from the first row, so only the rows after it have a divider of their own (`border-t pt-4`), and a divided list's first row has no padding above it (`first:pt-0`), nor its last row below it (`last:pb-0`) unless a form follows (Categories).
  - `SwitchRow`: a setting's label and what it does, with its switch beside them (`div[kura-switch-row]`, with the words projected into it). `[level]="3"` makes the label a row's `h3`, for a row in a `SectionCard`; without it it's a field's label. Every switch with words explaining it uses it, except one that turns a whole `SectionCard` on and off, which goes in the card's header.
- **An icon button that turns something on and off** (the viewer's Auto-hide controls and Info) is spartan's toggle (`hlmToggle`), which shows a background while it's on, rather than an icon button with `aria-pressed`, which looks the same either way. A button that already shows its state in what it holds keeps `aria-pressed` (triage's and buckets' tag keys, with their check).
- **Icons are Lucide,** through `@ng-icons/lucide`, provided by the component that shows them (`providers: [provideIcons({ … })]`). An icon next to text is `aria-hidden`.
- **Tooltips are spartan's** (`hlmTooltip`), for an icon that has no words beside it, and say the same as the icon's label (`aria-label`), or for a name shortened to fit its button, which they show in full, only while it's shortened (triage's presets, the buckets). One on an icon that isn't a button makes it reachable with Tab (`tabindex="0"`, `role="img"`) with the [focus ring](#focus), so the keyboard opens it too. A tooltip holds a few words, never something to click.
- **A grid tile's status marks are icons,** each in a secondary badge with its words in a tooltip, so a small tile keeps its image in view: archived (`lucideArchive`), deleted before (`lucideHistory`), a set (`lucideLayers`, the `SetBadge`), and any mark added later. They're the exception to a tooltip's icon being reached with Tab: they're inside the tile's link, which can't hold another control, so their labels are part of the link's name instead, and the viewer's info panel, which has the room, says every mark in full. A video's length and Animation keep their words.

## Focus

Everything you can click or type in shows a focus ring when it's reached by the keyboard: `outline-none focus-visible:ring-3 focus-visible:ring-ring/50`, as spartan's own components do. Never remove one without that.

A control that goes, or is disabled, as it's used never leaves the focus on the page, which would send the next Tab back to its top: the focus moves to the control nearest it (a tag's next ×, the control before it in the selection panel) or back to it once it's enabled again. A control that goes is marked `kuraRemovable` inside a `RemovalFocus` around it and the others like it, given the control to fall back on, which moves the focus to the next one, else the one before, else that control, and never to one that has only just appeared. A page whose action decides where the focus goes next uses `injectRefocusIfLost` instead, which moves it only when it was lost ([ADR 0011](adr/0011-tags.md#taking-a-tag-off-moves-the-focus-to-the-next-tags-)).

## Empty states and loading

- **Loading is placeholders** (`hlm-skeleton`, the size of what it stands in for), never a spinner or "Loading…".
- **Nothing to show** is an `EmptyState`, saying what would be here and how to get it.
- **A load that failed** is a `LoadError`.
- **Work in the background** shows its progress as a count and a progress bar (`BackgroundProgress`): "Indexing 1,234 of 5,000 files", "Importing from folders: 120 of 500 images", "Tidying: 40 of 300 files", "Looking up suggestions: 50 of 400 images". The top bar shows it on every page, across every library that's busy, and the libraries page shows each library's own beside it.
- **Work in the background that failed** says so where its progress was, until the next of its kind starts (`BackgroundFailure`): the API's words in destructive ("Couldn't finish indexing: the disk is full."), after the library's name in the top bar when kura has more than one, and a button to try again: Try again for indexing and looking up suggestions, Import from folders (the review) for an import, and Tidy (its dialog) for a Tidy, its undo or Keep sorted. A button that goes once it's used leaves the focus on the next failure's button, else the control after them (Safe mode in the top bar, or the library switcher when Safe mode is hidden; Remove on the libraries page).

## Wording

- **Sentence case** everywhere: titles, buttons, menus.
- **One word for each thing:**

  | Word | Means | Not |
  |---|---|---|
  | library | a folder kura manages, with its `.kura/` | collection, folder (when it means the library) |
  | image | one picture, animation or video, told apart by its contents | post, item, media |
  | picture | an image that's a still, not an animation or a video | photo, still |
  | file | a copy of an image on disk | |
  | set | images that belong together in an order, such as variants of one image or a comic's pages; an image is in one set at most, and a set has two images or more | pool, group |
  | base | a set's first image, the one the rest are variants of, which stands for the set in the grid | parent, cover |
  | duplicate | an image with more than one file, saved in more than one folder or under more than one name; Duplicates is the page that keeps one of its files, or all of them | copy (when it means the image) |
  | similar | two images that look alike though their contents differ: the same picture at another size, in another format or cropped; Duplicates lists them in pairs, to keep one or mark them not duplicates | near-duplicate, lookalike |
  | unreadable file | a file in the library kura couldn't read, so it has no image; kura reads it again whenever it changes | broken file, error |
  | ignore | keep an unreadable file as it is, without kura counting it as a problem, until it changes | dismiss, hide |
  | inbox | where new images land until they're sorted; the rest are archived | |
  | triage | going through a search one image at a time from the keyboard, archiving or deleting each | review |
  | preset | a tag on one of the number keys 1 to 9 in triage, which puts it on the image or takes it off | hotkey, shortcut |
  | bucket | one of up to nine tags, in order on the number keys, to sort images into: putting an image in one gives it the tag; Buckets is the screen that does it | folder, category (when it means a bucket) |
  | import from folders | tagging a library's images, once, from the folders they're in, after reviewing what each folder gives | folder rules, sync |
  | inbox folder | a folder whose images wait in the inbox when the folders are imported, like `_tosort`; files added from kura go in a batch folder inside it | |
  | add files | copying files into a library from kura, by dropping them on its page or with Add files; the files chosen stay where they were | upload, import (that's importing from folders) |
  | folder level | one of the categories a library's folders name, top level first: series, then character | |
  | fallback category | the category whose tag gives an archived image with no other place its folder, rather than `unsorted`: artist, say | |
  | correct | change what a folder gives in the import's review from what was suggested | override, edit |
  | place | the folder an archived image belongs in, from its tags of the folder levels: its series' folder with its character's inside it, its character's own folder when it has no series, its artist's (the fallback category's) when it has neither, each named after its tag or one of its aliases, or `unsorted` | location, destination |
  | Tidy | moving every archived image's files into its place, after a summary of what it would do; Undo the last Tidy puts them back | sort, organise, clean up |
  | Keep sorted | kura moving an archived image into its place by itself, a few seconds after it's archived or its tags change | auto-sort, sync |
  | tag | a name an image is tagged with | label, keyword |
  | category | one of a library's kinds of tag (Danbooru's artist, series, character, general and meta to start with): the kind of thing a tag names | type (that's an image's picture, animation or video) |
  | prefix | what's typed before a tag's name, with a colon, to make it in a category: the category's name or another of its prefixes (`character:`, `char:`) | |
  | default | the category a tag typed without a prefix goes in | |
  | alias | another name that stands for a tag: typing it uses the tag | synonym |
  | parent, child | a tag's parents are the tags it implies, its children the tags that imply it | |
  | implied | a tag an image has because another of its tags implies it | inherited |
  | suggestion | a tag or a rating kura offers for an image, from its post on Danbooru or its file name, waiting until it's added or dismissed | recommendation, match |
  | look up | ask Danbooru about images by their MD5 hashes, to suggest tags | scan, fetch, sync |
  | source | the web address an image came from, from its post on Danbooru or added by hand | origin, URL |
  | dismiss | turn a suggestion down, so it stops waiting | reject, ignore |
  | rating | general, sensitive, questionable or explicit, or unrated, in a library with ratings on | |
  | search | what's typed in a library's search box, and finding the images it matches | query |
  | term | one word of a search: a tag, or one of kura's own like `rating:e` or `order:random` | metatag, keyword |
  | safe mode | showing only general and sensitive images everywhere, the switch in the top bar: lists leave the rest out (unrated, questionable and explicit), and the viewer blurs one behind "Hidden by safe mode" with Show anyway | NSFW filter |
  | snapshot | a copy of a library's database that kura keeps in its `.kura/backups/` | backup |
  | trash | the desktop's trash, where deleting sends files | bin, recycle bin |
  | the PC kura runs on, this PC | the machine kura runs on, with the images, which never signs in and is where everything is changed | the server, the host |
  | other device | a phone or another computer on the home network viewing kura, signed in with its password; it can view but never change anything | client, remote |
  | sign in, sign out | a device starting and ending its time with kura's password; Sign out every device signs every other device out | log in, log out |

- **Delete** means sending an image's files, a duplicate's other files, or an unreadable file, to the trash: kura never deletes a file outright, and its words never suggest it might. An image whose contents come back after being deleted is "Deleted before".
- **Open** is the button on a settings row that goes to that row's page (Import from folders, Unreadable files, Duplicates): the row's heading already says what it is, so the button doesn't repeat it. Its accessible name is both, the button then the heading (`aria-labelledby`, "Open Duplicates"), so a list of the page's links tells them apart. It has no icon: a button's icon shows what it does, and one here would only show what the row is about. A row whose button does the thing itself is named for it (Tidy).
- **Errors** say what couldn't happen: "Couldn't …". The API's error bodies are written for the person using kura and shown as they are.
- **"…" not three dots.**
- **The app's name is "kura",** in lowercase, everywhere.

## What CI checks

`npm run check:css` runs two checks over `src/`, skipping `src/app/ui/` (both read their files from `scripts/site-files.mjs`):

- `scripts/check-plain-css.mjs`: a stylesheet rule, in a file or a component's `styles`, that's a lone class (or `:host`) with only layout and text a utility already says.
- `scripts/check-classes.mjs`: in templates and `host` classes (`class`, `[class]`, `[class.x]`, `[ngClass]` and a host's `'[class]'`), a bracket value or selector, a colour from Tailwind's palette, a text size off the [scale](#type) and a `style` attribute; in any stylesheet, `@apply`, and a hex colour outside the theme's own files.
