# 0019: Suggestions from Danbooru

kura suggests tags and a rating for images Danbooru has, found by their MD5 hashes, and reads the tags in the file names Danbooru gives its downloads. How it's laid out is in [architecture.md](../architecture.md#suggestions).

## Nothing is sent until someone asks

A library's MD5 hashes tell a third party which images someone has, so looking up is off until Look up is pressed or Look up automatically is turned on, and it starts with only the inbox. Only hashes are sent, never an image or a file's name, and the User-Agent is a generic one that names neither kura nor who's using it. `api/Kura/Suggestions/Danbooru.cs`, `api/Kura/Data/LibrarySettings.cs` (`LookUpFrom`, `LookUpAutomatically`)

## Turning suggestions off keeps what's already stored

Not every library holds images Danbooru would know, so suggestions can be turned off per library (or turned off when adding a new library, alongside ratings). Turning them off hides the suggestion controls, the `suggestions` search completion and the `Y` and `Shift+Y` key hints, refuses lookups, `suggestions` searches, and adding or dismissing a suggestion (from a page left open, say), clears any lookup error, stops automatic lookups and returns empty suggestions for images, while keeping existing `danbooru_lookup` and `suggestion` rows and the other suggestion settings so turning them back on brings them straight back without asking Danbooru again (and resumes automatic lookups if that was on). Re-adding a folder that already has a `.kura/library.db` keeps its saved ratings and suggestions settings rather than overwriting them with the Add a library dialog's switches. Undoing still works, bringing back a dismissed suggestion included, since it only reverses what was done while they were on. `api/Kura/Data/LibrarySettings.cs` (`Suggestions`), `api/Kura/Libraries/Library.cs` (`SetSuggestionsAsync`, `OpenDatabaseAsync`), `api/Kura/Suggestions/ImageSuggestions.cs` (`OfImageAsync`), `api/Kura/Suggestions/SuggestionService.cs` (`RefuseWhileOff`), `api/Kura/Search/SearchFilter.cs`

**A lookup already running is stopped, not left to finish.** One waiting to ask a busy Danbooru again can wait for minutes, and would send more hashes after someone said not to. So each run has a cancellation of its own, and the images it was asking about are asked about again by the next lookup. Turning suggestions back on starts one only if they're looked up automatically: one asked for by hand isn't picked up again. `api/Kura/Suggestions/Suggester.cs` (`Stop`)

**One request can change them with the lookup settings,** so off is applied before those settings and on after them: a lookup they'd start never runs in a library whose suggestions are being turned off, and one that turning them on starts uses the new settings. `api/Kura/Libraries/LibraryService.cs` (`ChangeAsync`)

## Danbooru is asked about many images at once, by one client every library shares

`md5:` takes a list, and one request answers for 100 hashes, so a library of thousands takes dozens of requests rather than thousands. The client is a singleton that sends one request at a time, at most one a second, so two libraries looking up together don't double the rate. The search says `status:any`, so a deleted post's tags are found however Danbooru treats a search that doesn't. A busy answer (429, 5xx) or none at all is tried twice more, waiting as long as `Retry-After` says (up to 2 minutes), then the lookup stops and says so. What it had found by then is saved, so Try again carries on from there. `api/Kura/Suggestions/Danbooru.cs` (`FindAsync`), `api/Kura/Suggestions/Suggester.cs`

## Each image is asked about once, whether or not Danbooru knew it

A `danbooru_lookup` row is written for every image looked up, found or not, and an image with one is never asked about again: most images of a library that Danbooru doesn't have would otherwise be asked about on every pass. It's saved with the image's suggestions in one transaction. A deleted image that's restored gets its row and suggestions back with it. `api/Kura/Suggestions/Suggester.cs` (`SaveAsync`), `api/Kura/Libraries/DeletionService.cs`

## An MD5 in the file's name is looked up too

Danbooru's smaller versions (`sample-<md5>.jpg`) have contents of their own, which Danbooru doesn't look up, but their name has the original's MD5. An image whose own hash finds nothing uses the post its name's hash finds. `api/Kura/Suggestions/Suggester.cs` (`HashesOf`), `api/Kura/Suggestions/DanbooruFileName.cs` (`Md5In`)

## File names are read only when there's no post, and only as far as they can be told apart

A name like `__hu_tao_genshin_impact_drawn_by_someone__<md5>.jpg` drops every tag's qualifier, turns punctuation into `_`, and runs characters into series with nothing between them. So:

- **A post wins:** its tags are complete, and the name's could only add worse copies of them.
- **The artists** come after `_drawn_by_`, so they're always read.
- **Characters and series are matched against the library's own tags and aliases,** the longest first. Two tags with the same name but for their qualifier (`lucy_(cyberpunk)`, `lucy_(fairy_tail)`) are told apart only when the qualifier is in the name too, and otherwise neither is suggested.
- **An unknown part is suggested as a character** only when it's everything before one known series and has no `and` in it. With no known series, nothing says where the character ends, so nothing but the artists is suggested.

`api/Kura/Suggestions/DanbooruFileName.cs`

## Suggestions keep Danbooru's names, and are matched to the library's tags as they're read

A `suggested_tag` keeps Danbooru's name and category, not a tag's id. Each time it's shown it's matched to a tag by name or alias, so an alias made for one image's suggestion maps it on every other image at once, and renaming, merging or deleting a tag needs nothing done to the suggestions. One that matches nothing makes a new tag when it's added, in the library's category with the prefix for Danbooru's (`artist`, `copyright` or `series`, `character`, `general`), or the default category. `api/Kura/Suggestions/ImageSuggestions.cs`

## Suggesting only existing tags hides the rest rather than dropping them

Danbooru tags far more than most libraries do, so a library can be set to suggest only tags it has, by name or alias. New ones are still saved when an image is looked up, and left out as suggestions are read: each image is asked about once, so ones dropped then could never come back, and this way turning the setting off, making a tag or adding an alias brings them back at once. `api/Kura/Suggestions/ImageSuggestions.cs` (`ExistingTagsWaiting`, `OfImageAsync`), `api/Kura/Data/LibrarySettings.cs` (`SuggestExistingOnly`)

## What's waiting is worked out, not stored

A suggestion waits while it isn't dismissed and the image doesn't have its tag, given or implied, so tagging the image by hand settles it, and taking the tag off brings it back. Accepting one stores nothing on it. A suggested rating waits only while the image is unrated and the library has ratings on, so it never replaces one chosen. The `suggestions` search and the image's details share these rules; the site applies the same ones to an image it has open, so a tag typed takes its suggestion away without asking the API again. `api/Kura/Suggestions/ImageSuggestions.cs` (`Waiting`), `src/app/shared/suggestions.ts` (`waitingSuggestions`)

The search finds a suggestion's tag by its name, then its alias, and asks whether the image has it, rather than going through the image's tags for one with that name. Both read the same, but once a large library's suggestions are nearly all added every one of them is checked, and only a tag's and an alias's name have an index: with 16,500 images and 40 suggestions on each, going through the image's tags made each step of triage take over 5 seconds. `api/Kura/Suggestions/ImageSuggestions.cs` (`TagsWaiting`)

## A post's source is saved without being accepted, and never replaces one

A tag changes what a search finds and where a file is tidied to, so it waits for someone to accept it. A source changes nothing else, and is worth having for every image looked up, so a lookup saves it on the image at once. It's saved only where there's none, so one added by hand is never lost, and since each image is looked up once, one cleared stays cleared. Danbooru's sources that aren't `http` or `https` links ("File provided by artist") are left out, as the viewer shows a source as a link. It's kept on the image rather than the lookup, since an image Danbooru doesn't have can have one too. The migration that moved the sources there drops the old column with SQL of its own, since EF's way of dropping one in SQLite builds the table again over several transactions, and one interrupted between them couldn't be run again. `api/Kura/Suggestions/Suggester.cs` (`SaveAsync`), `api/Kura/Libraries/ImageSource.cs`, `api/Kura/Migrations/20261224081011_ImageSources.cs`

## A pixiv file's source opens its artwork's page

Danbooru often gives the address of the file on pixiv's image server, which refuses a browser that follows a link to it. The link goes to the artwork's page instead, from the id in the file's name. That's worked out as it's shown, so the source stays as Danbooru or a person gave it. `src/app/shared/image-source.ts` (`sourceLink`)

## Danbooru's meta tags are left out

`highres`, `commentary_request` and the like describe Danbooru's copy and its post rather than the picture. Names kura's search couldn't find (with a `:` that reads as a term, say) are left out too, as they couldn't be made tags. `api/Kura/Suggestions/Danbooru.cs` (`Fields`), `api/Kura/Suggestions/Suggester.cs` (`SearchableAsync`)

## Adding every suggestion is one change to undo

`Y`, `Shift+Y`, Add all, Add existing tags and clicking a suggestion give the tags and the rating in one request (`AcceptAsync`), which reports both the tags the image didn't have given before (`given`) and the new ones it made (`created`). `Ctrl+Z` reverses them in one request (`UndoAsync`) rather than taking tags off one by one: it takes each `given` tag off the image, restores the rating, deletes every `created` tag that isn't used anywhere else (any image, alias, implication, preset, bucket, import choice or addition, or given a description), and returns fresh suggestions so deleted tags show as new again. Use another tag for a suggestion makes the alias and gives the tag as one change too, so undoing it removes both. `src/app/shared/image-edits.ts` (`accept`, `acceptExisting`, `acceptAs`), `api/Kura/Suggestions/SuggestionService.cs`

**`Y` adds only tags the library has, and the suggested rating.** Danbooru's long tail of tags is easy to bring into a library by accident, so the plain key leaves new tags waiting, and does nothing when only new ones are. `Shift+Y` adds everything, as Add all does. It isn't `Ctrl+Y`, which browsers use for redo and history, and Shift for the key's other form matches buckets' `Shift+1–9`. Only Shift counts, not the letter's case, so Caps Lock doesn't turn `Y` into adding everything. `src/app/shared/keys.ts` (`keyAction`), `src/app/shared/suggestions.ts` (`existingSuggestions`)

## Tests never reach Danbooru

Every test's app is pointed at an address with nothing on it or at a stand-in server (`Kura:DanbooruUrl`), so a test run sends nothing outside the machine and can't fail because Danbooru did. `api/Kura.Tests/Integration/KuraFactory.cs`, `api/Kura.Tests/Integration/StandInDanbooru.cs`, `e2e/fixtures.ts`
