# 0012: Search

A library is searched with Danbooru-style queries typed into the box above its grid: tags, `-` to exclude, `~` for either-or, `*` wildcards, and kura's own terms (`rating:`, `inbox`, `type:`, `width:`, `size:`, `tagcount:`, `folder:`, `order:`). The search is the `q` in the library's address, and the API reads it. How it's laid out is in [architecture.md](../architecture.md#search).

## The API reads the search, and the site only splits it into words

The site sends the search as typed (`GET …/images?q=`) and the API parses it, since most terms need the library's database to mean anything (a tag's name or alias, its implications, a category's prefix, a folder), and the viewer's previous and next have to follow the same search ([0010](0010-browsing-and-deleting.md)). The parser is a plain function with no database, so every term, quoting and refusal is unit-tested on its own, and turning its terms into a query against the database is a separate step. The site splits the text into words itself, by the same rules for spaces and quotes, but only for what it needs before the API answers: the word being typed for autocomplete, the `order:` the sort menu shows, and whether a random order needs a seed. `api/Kura/Search/SearchParser.cs` (`Parse`), `api/Kura/Search/SearchFilter.cs`, `src/app/shared/search.ts`

## A term kura can't read, or that names nothing, is refused rather than matching nothing

A search that matches nothing because of a typo looks the same as one that matched nothing, so the API refuses a search with a term it can't read (`rating:x`, `width:abc`, an unclosed `"`, a second `order:`), and one naming a tag, wildcard or folder the library doesn't have (`hu_taoo`, `nothing_*`, `folder:"blue arch"`), with a 400 whose message names the term. The site shows it under the box, and the grid says it couldn't search with a way to clear it, rather than a load error with Try again, which would only fail the same way. A rating term in a library with ratings off is refused too, since the ratings it would match are hidden. `api/Kura/Search/SearchParser.cs` (`Refused`), `src/app/pages/library/image-list.ts` (`searchError`)

## A tag is found by name or alias, and a prefix narrows only a wildcard

A tag term finds the tag it's the name or an alias of, and its images are found from `image_tag`, where the images it's implied on already have rows ([0011](0011-tags.md)), so searching a series finds every image of its characters with no walk of the implication graph. A category's prefix before a whole name is dropped (`character:hu_tao` is `hu_tao`), since the name already says which tag; before a wildcard it keeps to that category, so `character:*` is every image with a character tag and `-character:*` the ones still needing one. A wildcard matches names and aliases, through SQL's `LIKE` with `_` and `%` escaped, as a subquery rather than a list of ids, and `*` alone is any tag at all, so `-*` is the untagged images. `~` terms are one either-or group, as on Danbooru, and `-` and `~` work on every term but `order:`. `api/Kura/Search/SearchFilter.cs` (`TagAsync`, `WildcardAsync`)

## What searches read can't be a tag's or a category's name

A tag can't be called `inbox` or `archived`, or start with one of the terms and a colon (`rating:e`, `order:fast`), and a category or prefix can't be called one of the terms (`type`, `folder`), since a search would read them as the term and they could never be searched for. Danbooru has no tags like these, so nothing copied from it is refused. A tag with a `"` in its name is quoted when a link searches for it. `api/Kura/Tags/TagNames.cs` (`WhyNot`, `WhyNotPrefixed`), `src/app/shared/search.ts` (`searchTermFor`)

## A folder is matched by the start of its files' paths, in any case

`folder:` finds images with a file on disk at that folder or below it, by the start of the file's path relative to the library, `LIKE` ignoring case for ASCII, so `folder:"blue archive"` finds `Blue Archive/asuna/…`. Quotes keep the spaces folders often have, and slashes either side are dropped. `api/Kura/Search/SearchFilter.cs` (`FolderAsync`)

## `order:` replaces the sort menu, which shows the order in effect

A search's `order:` wins over the sort menu's choice, and running a search with one takes the menu's choice out of the address, so it never has two. The menu shows the order in effect wherever it came from, and choosing from it takes `order:` out of the search, so the order is in one place at a time. A random order from either needs a seed in the address for its pages and the viewer to agree ([0010](0010-browsing-and-deleting.md)), so a search that makes the order random gets a new seed, and Reshuffle works for both. `order:tagcount` is a sort of its own (most tags first, given and implied), so the menu has it too; the image's tag count is in its response for the cursor. `src/app/shared/browse-query.ts` (`orderOf`), `src/app/pages/library/grid-toolbar.ts` (`sortBy`), `src/app/pages/library/search-box.ts` (`submit`), `api/Kura/Libraries/ImageQuery.cs`

## A search adds to the history

Running a search adds to the browser's history, so Back goes to the search before, as on any site with a search box, where the toolbar's other choices replace the address ([0010](0010-browsing-and-deleting.md)). A tag clicked anywhere is a link to the search for it, so it does too, and its page is the pencil beside it. Clicked in the viewer, the viewer closes onto the new search, and the grid only scrolls back to the image last viewed when its search is the one the image was viewed under, since the image may not be in the new one. `src/app/components/tag-link/tag-link.ts`, `src/app/pages/library/image-list.ts` (`lastViewed`), `src/app/pages/library/image-grid.ts`

## Safe mode is the browser's, and the API applies it only where there are ratings

Safe mode is a switch in the top bar, on unless turned off, kept in the browser like the thumbnail size, since it's about who can see the screen rather than about a library. It sends `safe=true` with every list of images and the viewer's neighbours, and the API hides questionable and explicit images only in a library with ratings on: a library with ratings off keeps its old ratings ([0011](0011-tags.md)), and hiding images by ratings nobody can see would hide them for no reason. An image opened by its own address still shows, since it was asked for by name, and tags' counts count every image. `src/app/services/safe-mode.service.ts`, `api/Kura/Search/SearchFilter.cs` (`PredicatesAsync`)

## Recent searches are a library's, kept when a search loads

The last 10 searches are kept in the browser per library, since a search names that library's tags, and a search is kept once its first page loads without an error, so a typo the API refused isn't offered again. `src/app/services/recent-searches.service.ts`, `src/app/pages/library/image-list.ts` (`loadFirstPage`)

## The search box completes one word of its text through spartan's autocomplete

spartan's autocomplete completes a whole field, so each suggestion carries the whole text it leaves (the word at the caret replaced, its `-` or `~` kept, and a space after a finished word) as its label, which the autocomplete writes into the field when it's picked, and the field is set at once as the tag field is ([0011](0011-tags.md)), so the next key lands on the new text. A term that takes a value (`rating:`) leaves the caret after its colon and opens the suggestions again for its values. Enter runs the search unless it picked a suggestion, which the box knows from the pick in the same key press. The box handles Escape itself, before the autocomplete, which would otherwise empty the field: Escape closes the suggestions, or puts back the search being shown and leaves the box. `src/app/pages/library/search-box.ts`
