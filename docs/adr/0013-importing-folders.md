# 0013: Importing from folders

A library added with its images already sorted into folders gets that sorting as tags, once, after a review of what each folder gives. How it's laid out is in [architecture.md](../architecture.md#importing-from-folders).

## Folders are imported once, and the tags are the source of truth after

The import tags every image from its folders and then forgets the folders: nothing keeps a rule for each folder that goes on tagging the images in it. Rules that kept applying would make the folders and the tags two sources of truth, kept in step both ways once Tidy moves files to match their tags, and every way they could disagree needs a rule of its own: a tag a rule gives that can't be removed by hand, since the rule would put it back; ratings marked as set by hand, so a rule doesn't replace them; changing a rule and choosing whether to apply it to what's already there, which leaves tags no rule gives any more. Importing once leaves one source of truth. Tags from the import are ordinary tags, marked as from a folder (`TagSource.Folder`) only to say where they came from: removing one removes it. The import only adds tags and only rates unrated images, so running it again after adding folders fills in what's new without undoing anything done since. `api/Kura/Folders/ImportService.cs`, `api/Kura/Folders/FolderImport.cs`

## A folder adds up the folders above it

A folder gives its own tags and those of every folder above it, the ratings of the nearest one with any (so `genshin/hutao/_lewd`'s questionable and explicit win over a series-wide general), and is an inbox folder when it or any folder above it is one, except the library's own folder: everything is inside that, so its inbox mark keeps only the files loose in it in the inbox, while `_tosort` keeps the batch folders inside it there too. An image with files in several folders (a `_tosort` copy and a character folder's) gets all their tags and is archived when any one of its folders gives it tags without being an inbox folder. A folder with several ratings gives its unrated images the lowest, which for a folder like `_lewd` is the likelier and is hidden by safe mode either way, where leaving them unrated would show them. The import never moves an image back to the inbox. `api/Kura/Folders/ImportPlan.cs`

## Nothing knows any one person's folder names

The suggestions come from the shape of the tree, never from a list of names, since one person's `_lewd` and `_tosort` are another's `nsfw` and `unsorted`. A name in more than one folder is listed once in the review, and the person says once whether it means the same everywhere (a kind of folder, like `_lewd`, given to every folder with it) or something different in each (`mari` under two series). A name starts as different in each only when every folder with it is at one level, below the top, of levels that belong to each other, and there are fewer than four of them, since that's how the same character's name looks under two series; anything at different depths, or in many folders, is far more often a kind of folder. A name different in each is qualified with its parent's name when its tag would be new, as Danbooru does (`mari_(blue_archive)`), since the same name would make two characters one tag. `api/Kura/Folders/ImportPlanner.cs` (`Repeated`)

## A folder's suggestion comes from its level, its siblings and the folders above it

A folder at one of the library's folder levels suggests a tag from its name in that level's category; when the levels belong to each other, only inside a folder that has a tag of the level above, so a top-level `2023` (which suggests nothing, being a date) doesn't make its folders characters. Any other folder suggests a tag in the library's default category, so a library sorted by topic (`reactions/cats`) or with no levels gets suggestions too; names that are only dates or numbers suggest nothing, and underscores around a name are dropped (`_yuri` → `yuri`). A name made of its siblings' names joined by `_`, `&`, `and`, `+` or `,` suggests each of theirs, found by splitting it into sibling names that may have underscores of their own (`hu_tao_zhongli` beside `hu_tao` and `zhongli`). Folders inside an inbox folder suggest nothing, since what's in them is unsorted. The implications the review offers are worked out from the tags accepted, not suggested folder by folder, so a series tag corrected from `hsr` to `honkai_star_rail` is the one its characters imply. `api/Kura/Folders/ImportPlanner.cs` (`ReviewFolder`, `Joined`), `api/Kura/Folders/ImportService.cs` (`ImplyAsync`)

## The API reviews the choices, and the site only keeps them

The site keeps the person's choices (the folder levels, whether they belong to each other, what each repeated name means, and each folder corrected) and sends them all to `POST …/import/review` whenever one changes, which works out every folder's suggestion again from them; importing sends the same choices to `POST …/import`. So the suggestions are worked out in one place, which unit tests cover, and a choice that changes others (marking `_tosort` an inbox clears the folders inside it) needs nothing of its own in the site. Reviewing all of `~/Pictures/anime` (419 folders) takes about a tenth of a second. `src/app/pages/folder-import/folder-import.page.ts`

## The folders are read from the disk, and counted in files

The review lists the folders on disk with the files in each and the folders inside it, rather than the folders the database knows of with their images, since it comes straight after a library is added, while indexing is still reading its files, and has to show every folder. Walking the 16,500 files of `~/Pictures/anime` takes about 15 ms once they're in the disk cache. `api/Kura/Indexing/FolderScan.cs` (`Folders`)

## The import runs in the background, in batches, and catches up with indexing

Applying the import goes through the library's images by id a batch of 500 to a transaction, so the indexer's writes go on between batches, and its progress is in the library's status. It keeps going past the images there were when it started, so images indexed while it runs are imported too; images indexed after it ends are new files, which take their neighbours' tags instead. The whole of `~/Pictures/anime` (16,500 images, about 20,000 tags given) takes under 2 seconds. `api/Kura/Folders/FolderImport.cs` (`RunAsync`)

## A new file takes its neighbours' shared tags

A new image whose file is in a folder with at least three other images that all have the same given tags gets those tags as it's indexed, in the same transaction that writes it, marked as from a folder, and lands archived when its neighbours all are; when they're all rated, it gets the lowest of their ratings. This is what keeps saving a batch straight into a character's folder tagged without any rule: the folder's images say what it means. Three keeps one stray image from setting a folder's meaning, and the library's own folder is left out, since what's loose in it is unsorted. The neighbours are found with a range over the file table's path index (`folder/` up to `folder0`, since `0` follows `/`) rather than a prefix match, which SQLite can't use the index for, and a library with no tags or ratings at all, as every library is while its first indexing runs, skips looking. `api/Kura/Folders/Neighbours.cs`, `api/Kura/Indexing/Indexer.cs` (`ApplyAsync`)

## Folder levels are a column on the categories

A library's folder levels are its categories' `FolderLevel`, 1 for the top level, so a deleted category takes its level with it and a renamed one keeps it, and whether they belong to each other is `library_settings.NestedLevels`. The migration sets series then character for a library with both, which new libraries get too, since they're made by the same migrations. Tidy uses them to make a character's folder inside its series'. `api/Kura/Data/Category.cs`, `api/Kura/Migrations/20261219045152_FolderLevels.cs`

## The grid loads again when an import finishes

An import changes the tags and status of images the grid may be showing, so the library's status says when the last one finished (`importedAt`), and the grid loads its images again when that changes, for the reason it reads `indexedAt` rather than watching progress end ([0009](0009-libraries-and-indexing.md)): an import of a few images can start and finish between two events. `api/Kura/Libraries/Library.cs` (`SetImporting`), `src/app/pages/library/image-list.ts`

## The review comes when a library with folders and no tags is added

Adding a library goes to the review when it has folders and no tags, and to the library otherwise, so a folder added again with its `.kura/` keeps its tags without being asked. Skipping saves nothing; the library's settings page opens the review again. `src/app/components/add-library-dialog/add-library-dialog.ts`
