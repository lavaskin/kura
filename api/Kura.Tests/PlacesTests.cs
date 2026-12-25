using System.Data.Common;
using Kura.Data;
using Kura.Folders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Kura.Tests;

public sealed class PlacesTests
{
	private const int GenshinImpact = 1;
	private const int Ff7 = 2;
	private const int Raiden = 3;
	private const int Yae = 4;
	private const int YaoYao = 5;
	private const int Tifa = 6;
	private const int Frieren = 7;
	private const int Ubel = 8;
	private const int UnsortedSeries = 9;
	private const int InboxSeries = 10;
	private const int LewdCharacter = 11;
	private const int BlueArchive = 12;
	private const int Mari = 13;
	private const int Minah = 14;
	private const int Imoco = 15;
	private const int Raichiyo = 16;
	private const int Vtuber = 17;
	private const int Hololive = 18;
	private const int Ina = 19;
	private const int Ironmouse = 20;

	private static readonly Dictionary<int, string> Names = new()
	{
		[GenshinImpact] = "genshin_impact",
		[Ff7] = "final_fantasy_vii",
		[Raiden] = "raiden_shogun",
		[Yae] = "yae_miko",
		[YaoYao] = "yao_yao",
		[Tifa] = "tifa_lockhart",
		[Frieren] = "frieren",
		[Ubel] = "ubel",
		[UnsortedSeries] = "unsorted",
		[InboxSeries] = "inbox",
		[LewdCharacter] = "lewd",
		[BlueArchive] = "blue_archive",
		[Mari] = "mari_(blue_archive)",
		[Minah] = "minah",
		[Imoco] = "imoco",
		[Raichiyo] = "raichiyo33",
		[Vtuber] = "vtuber",
		[Hololive] = "hololive",
		[Ina] = "ina",
		[Ironmouse] = "ironmouse",
	};

	private static readonly Dictionary<int, IReadOnlyList<string>> Aliases = new()
	{
		[GenshinImpact] = ["genshin"],
		[Ff7] = ["ff7"],
		[Raiden] = ["raiden"],
		[Tifa] = ["tifa"],
	};

	private static int _ids;

	[Fact]
	public void An_images_place_is_its_series_folder_with_its_characters_inside_it()
	{
		var places = Make(
		[
			Image([GenshinImpact], [Raiden], "genshin/raiden/a.png"),
			Image([GenshinImpact], [Raiden], "genshin/raiden/_lewd/b.png"),
			Image([Ff7], [Tifa], "ff7/tifa lockhart/c.png"),
		]);

		Assert.Equal("genshin/raiden", places.Of(Image([GenshinImpact], [Raiden], "genshin/raiden/bikini-four/d.png")));
		Assert.Equal("ff7/tifa lockhart", places.Of(Image([Ff7], [Tifa], "_tosort/e.png")));
	}

	[Fact]
	public void Several_characters_of_one_series_or_none_go_in_the_series_folder_and_no_series_or_several_in_unsorted()
	{
		var places = Make([Image([GenshinImpact], [Raiden], "genshin/raiden/a.png")]);

		Assert.Equal("genshin", places.Of(Image([GenshinImpact], [Raiden, Yae], "genshin/raiden_yae/b.png")));
		Assert.Equal("genshin", places.Of(Image([GenshinImpact], [], "genshin/c.png")));
		Assert.Equal(Places.Unsorted, places.Of(Image([], [], "minah/d.png")));
		Assert.Equal(Places.Unsorted, places.Of(Image([GenshinImpact, Ff7], [Raiden, Tifa], "genshin/e.png")));
	}

	[Fact]
	public void A_character_with_no_series_gets_a_top_level_folder_of_its_own_and_several_with_none_go_in_unsorted()
	{
		var places = Make(
		[
			Image([], [Ubel], "ubel/a.png"),
			Image([], [Ubel], "chaesu/ubel/Nov26/b.png"),
			Image([], [Ubel], "chaesu/ubel/c.png"),
			Image([], [Yae], "chaesu/d.png"),
			Image([Frieren], [Ubel], "frieren/e.png"),
		]);

		Assert.Equal("ubel", places.Of(Image([], [Ubel], "ubel/_lewd/f.png")));
		Assert.Equal("yae miko", places.Of(Image([], [Yae])));
		Assert.Equal(Places.Unsorted, places.Of(Image([], [Ubel, Yae], "chaesu/g.png")));
		Assert.Equal("frieren/ubel", places.Of(Image([Frieren], [Ubel], "chaesu/h.png")));
	}

	[Fact]
	public void An_image_with_no_other_place_goes_into_its_fallback_tags_top_level_folder_and_one_with_none_or_several_in_unsorted()
	{
		var places = Make(
			[
				ImageOf([], [Ubel, Yae], [Minah], "Minah/a.png"),
				ImageOf([], [], [Minah], "Minah/_lewd/b.png"),
				ImageOf([Frieren], [Ubel], [Minah], "frieren/ubel/c.png"),
			],
			kinds: ["_lewd"],
			fallback: "artist");

		Assert.Equal("Minah", places.Of(ImageOf([], [Ubel, Yae], [Minah])));
		Assert.Equal("Minah", places.Of(ImageOf([], [], [Minah])));
		Assert.Equal("imoco", places.Of(ImageOf([], [], [Imoco])));
		Assert.Equal("ubel", places.Of(ImageOf([], [Ubel], [Minah])));
		Assert.Equal("frieren", places.Of(ImageOf([Frieren], [Ubel, Yae], [Minah])));
		Assert.Equal(Places.Unsorted, places.Of(ImageOf([], [Ubel, Yae], [])));
		Assert.Equal(Places.Unsorted, places.Of(ImageOf([], [], [Minah, Imoco])));
		Assert.Equal(Places.Unsorted, places.Of(ImageOf([GenshinImpact, Ff7], [], [Minah])));
	}

	[Fact]
	public void A_fallback_tag_with_no_folder_named_after_it_takes_the_top_level_folder_holding_most_of_its_images_with_no_other_place()
	{
		var places = Make(
			[
				ImageOf([], [], [Minah], "Minah/a.png"),
				ImageOf([], [], [Minah], "art/b.png"),
				ImageOf([], [], [Minah], "art/c.png"),
				ImageOf([], [], [Minah], "art/d.png"),
				ImageOf([], [Ubel, Yae], [Imoco], "chaesu/Nov26/e.png"),
				ImageOf([], [], [Imoco], "chaesu/_lewd/f.png"),
				ImageOf([], [], [Imoco], "sketches/g.png"),
				ImageOf([Frieren], [], [Imoco], "frieren/h.png"),
				ImageOf([Frieren], [], [Imoco], "frieren/i.png"),
				ImageOf([], [], [Raichiyo], "_lewd/j.png"),
			],
			kinds: ["_lewd"],
			fallback: "artist");

		Assert.Equal("Minah", places.Of(ImageOf([], [], [Minah])));
		Assert.Equal("chaesu", places.Of(ImageOf([], [], [Imoco])));
		Assert.Equal("raichiyo33", places.Of(ImageOf([], [], [Raichiyo])));
		Assert.Equal([new FolderRename(Minah, "art", "Minah")], places.Renames());
	}

	[Fact]
	public void With_levels_that_stand_on_their_own_an_image_with_no_tag_of_the_first_goes_into_its_fallback_tags_folder()
	{
		var places = Make([ImageOf([], [Raiden], [Minah], "minah/a.png")], second: false, fallback: "artist");

		Assert.Equal("minah", places.Of(ImageOf([], [Raiden], [Minah])));
		Assert.Equal("genshin impact", places.Of(ImageOf([GenshinImpact], [Raiden], [Minah])));
	}

	[Fact]
	public void A_tags_folder_is_one_named_after_it_or_an_alias_with_or_without_its_qualifier_holding_most_of_its_images_the_tags_own_name_winning_a_tie()
	{
		var places = Make(
		[
			Image([GenshinImpact], [Raiden], "genshin/raiden/a.png"),
			Image([GenshinImpact], [Raiden], "genshin/raiden/b.png"),
			Image([GenshinImpact], [Raiden], "mihoyo/raiden/c.png"),
			Image([GenshinImpact], [Raiden], "genshin/Raiden Shogun/d.png"),
			Image([Ff7], [Tifa], "ff7/tifa/e.png"),
			Image([Ff7], [Tifa], "Final Fantasy VII/tifa/f.png"),
			Image([BlueArchive], [Mari], "blue archive/mari/g.png"),
		]);

		Assert.Equal("genshin/raiden", places.Of(Image([GenshinImpact], [Raiden])));
		Assert.Equal("Final Fantasy VII/tifa", places.Of(Image([Ff7], [Tifa])));
		Assert.Equal("blue archive/mari", places.Of(Image([BlueArchive], [Mari])));
	}

	[Fact]
	public void A_folder_not_named_after_its_tag_or_an_alias_is_never_its_folder_so_a_series_comes_before_a_folder_named_after_its_character_regression_hatsune_miku_went_inside_itself()
	{
		var places = Make(
		[
			Image([Frieren], [Ubel], "ubel/a.png"),
			Image([Frieren], [Ubel], "ubel/beach/b.png"),
			Image([Frieren], [Ubel], "ubel/beach/c.png"),
			Image([GenshinImpact], [Yae], "genshin/d.png"),
			Image([GenshinImpact], [Yae], "genshin/drunkard/e.png"),
			Image([GenshinImpact], [Yae], "genshin/drunkard/f.png"),
		]);

		Assert.Equal("frieren/ubel", places.Of(Image([Frieren], [Ubel])));
		Assert.Equal("genshin/yae miko", places.Of(Image([GenshinImpact], [Yae])));
	}

	[Fact]
	public void A_folder_holding_most_of_a_tags_images_under_another_name_and_mostly_its_is_renamed_after_the_tag()
	{
		var places = Make(
		[
			Image([Frieren], [Ubel], "sousou/ubel-chan/a.png"),
			Image([Frieren], [Ubel], "sousou/ubel-chan/b.png"),
			Image([Frieren], [], "sousou/c.png"),
			Image([GenshinImpact], [Yae], "genshin/yae swimsuit/d.png"),
			Image([GenshinImpact], [Yae], "genshin/e.png"),
			Image([Ff7], [Tifa], "tifa lockhart/f.png"),
			Image([], [Yae], "chaesu/g.png"),
			Image([], [Raiden], "chaesu/h.png"),
		]);

		Assert.Equal(
			[
				new FolderRename(Frieren, "sousou", "frieren"),
				new FolderRename(Ubel, "sousou/ubel-chan", "frieren/ubel"),
				new FolderRename(Ff7, "tifa lockhart", "final fantasy vii"),
			],
			places.Renames());
		Assert.Equal("final fantasy vii/tifa lockhart", places.Of(Image([Ff7], [Tifa])));
	}

	[Fact]
	public void A_folder_holding_most_of_a_tags_images_is_renamed_even_when_a_folder_named_after_the_tag_holds_a_few_so_its_name_can_be_kept()
	{
		var places = Make(
		[
			Image([GenshinImpact], [YaoYao], "genshin/yaoyao/a.png"),
			Image([GenshinImpact], [YaoYao], "genshin/yaoyao/b.png"),
			Image([GenshinImpact], [YaoYao], "genshin/yao yao/c.png"),
		]);

		Assert.Equal([new FolderRename(YaoYao, "genshin/yaoyao", "genshin/yao yao")], places.Renames());
	}

	[Fact]
	public void A_folder_that_stays_another_tags_isnt_listed_as_renamed_after_the_tag_most_of_its_images_have()
	{
		var places = Make(
		[
			Image([Hololive], [Ina], "vtuber/ina/a.png"),
			Image([Hololive], [Ina], "vtuber/ina/b.png"),
			Image([Vtuber], [Ironmouse], "vtuber/ironmouse/c.png"),
		]);

		Assert.Empty(places.Renames());
		Assert.Equal("hololive/ina", places.Of(Image([Hololive], [Ina])));
		Assert.Equal("vtuber/ironmouse", places.Of(Image([Vtuber], [Ironmouse])));
	}

	[Fact]
	public void With_levels_that_stand_on_their_own_only_the_first_makes_a_place()
	{
		var places = Make([Image([GenshinImpact], [Raiden], "genshin/raiden/a.png")], second: false);

		Assert.Equal("genshin", places.Of(Image([GenshinImpact], [Raiden], "genshin/raiden/b.png")));
		Assert.Equal(Places.Unsorted, places.Of(Image([], [Raiden], "genshin/raiden/c.png")));
	}

	[Fact]
	public void Images_of_several_series_or_characters_and_inbox_and_kind_folders_never_make_a_tags_folder()
	{
		var places = Make(
			[
				Image([GenshinImpact], [Raiden], "genshin/raiden/a.png"),
				Image([GenshinImpact], [Raiden, Yae], "genshin/yae/b.png"),
				Image([GenshinImpact], [Raiden, Yae], "genshin/yae miko/c.png"),
				Image([GenshinImpact], [Yae], "genshin/_tosort/yae miko/d.png"),
				Image([GenshinImpact, Ff7], [], "ff7/f.png"),
				Image([Frieren], [Ubel], "frieren/_lewd/g.png"),
				Image([Ff7], [], $"{Places.Unsorted}/h.png"),
			],
			inboxes: ["_tosort"],
			kinds: ["_lewd"]);

		Assert.Equal("genshin/raiden", places.Of(Image([GenshinImpact], [Raiden])));
		Assert.Equal("genshin/yae miko", places.Of(Image([GenshinImpact], [Yae])));
		Assert.Equal("final fantasy vii", places.Of(Image([Ff7], [])));
		Assert.Equal("frieren/ubel", places.Of(Image([Frieren], [Ubel])));
		Assert.Empty(places.Renames());
	}

	[Fact]
	public void A_tag_with_no_folder_gets_one_named_after_it_and_a_characters_goes_inside_its_series()
	{
		var places = Make([Image([GenshinImpact], [Raiden], "genshin/raiden/a.png")]);

		Assert.Equal("genshin/yao yao", places.Of(Image([GenshinImpact], [YaoYao])));
		Assert.Equal("final fantasy vii/tifa lockhart", places.Of(Image([Ff7], [Tifa])));
	}

	[Fact]
	public void A_new_folder_is_never_unsorted_an_inbox_folder_or_a_kind_of_folder_regression_a_series_named_unsorted_made_unsorted_its_folder()
	{
		var places = Make(
			[Image([Frieren], [Ubel], "frieren/ubel/a.png"), Image([UnsortedSeries], [Ubel], $"{Places.Unsorted}/b.png")],
			inboxes: ["inbox"],
			kinds: ["lewd"]);

		Assert.Equal("unsorted (series)", places.Of(Image([UnsortedSeries], [])));
		Assert.Equal("unsorted (series)/ubel", places.Of(Image([UnsortedSeries], [Ubel])));
		Assert.Equal("inbox (series)", places.Of(Image([InboxSeries], [])));
		Assert.Equal("frieren/lewd (character)", places.Of(Image([Frieren], [LewdCharacter])));
	}

	[Theory]
	[InlineData("yao_yao", "yao yao")]
	[InlineData("mari_(blue_archive)", "mari (blue archive)")]
	[InlineData("fate/grand_order", "fate grand order")]
	[InlineData(".hack//sign", "_.hack sign")]
	[InlineData("___", "_")]
	public void A_new_folder_is_named_after_its_tag_with_spaces_and_never_hidden(string tag, string folder)
	{
		Assert.Equal(folder, Places.FolderNameOf(tag));
	}

	[Fact]
	public void Only_files_out_of_their_place_move()
	{
		var raiden = Image([GenshinImpact], [Raiden], "genshin/raiden/a.png", "_tosort/a.png", "genshin/raiden/_lewd/a.png");
		var moves = Make([raiden], inboxes: ["_tosort"]).Moves();

		Assert.Equal(
			[("_tosort/a.png", "genshin/raiden"), ("genshin/raiden/_lewd/a.png", "genshin/raiden")],
			moves.Select(move => (move.From, move.To)));
	}

	[Fact]
	public async Task Loading_places_reads_all_queries_inside_one_transaction_regression_wal_queries_saw_different_snapshots()
	{
		using var folder = new TempFolder();
		string database = Path.Combine(folder.Path, "library.db");
		await using (var setup = LibraryDb.Open(database))
		{
			await setup.Database.MigrateAsync();
		}

		var recorded = new RecordingCommands();
		var options = new DbContextOptionsBuilder<LibraryDb>()
			.UseSqlite(LibraryDb.ConnectionString(database))
			.AddInterceptors(recorded)
			.Options;
		await using var db = new LibraryDb(options);

		var loaded = await Places.LoadAsync(db, CancellationToken.None);

		Assert.NotNull(loaded);
		Assert.True(recorded.Transactions.Count > 1);
		Assert.All(recorded.Transactions, transaction => Assert.NotNull(transaction));
		Assert.Single(recorded.Transactions.Distinct());

		recorded.Transactions.Clear();
		await using (await db.BeginReadTransactionAsync(CancellationToken.None))
		{
			Assert.NotNull(await Places.LoadAsync(db, CancellationToken.None));
		}

		Assert.True(recorded.Transactions.Count > 1);
		Assert.All(recorded.Transactions, transaction => Assert.NotNull(transaction));
		Assert.Single(recorded.Transactions.Distinct());
	}

	private sealed class RecordingCommands : DbCommandInterceptor
	{
		public List<DbTransaction?> Transactions { get; } = [];

		public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
			DbCommand command,
			CommandEventData eventData,
			InterceptionResult<DbDataReader> result,
			CancellationToken cancellationToken = default)
		{
			Transactions.Add(command.Transaction);
			return ValueTask.FromResult(result);
		}
	}

	private static Places Make(
		IReadOnlyList<ArchivedImage> archived,
		bool second = true,
		IReadOnlyList<string>? inboxes = null,
		IReadOnlyList<string>? kinds = null,
		string? fallback = null) =>
		new(
			archived,
			Names,
			Aliases,
			new ImportedFolders(
				new Dictionary<string, bool>(),
				(inboxes ?? []).Select(name => (name, true)).Concat((kinds ?? []).Select(name => (name, false))).ToDictionary(),
				new HashSet<string>()),
			second ? ["series", "character"] : ["series"],
			fallback);

	private static ArchivedImage Image(int[] first, int[] second, params string[] files) => ImageOf(first, second, [], files);

	private static ArchivedImage ImageOf(int[] first, int[] second, int[] fallback, params string[] files) =>
		new(
			Interlocked.Increment(ref _ids),
			first.ToHashSet(),
			second.ToHashSet(),
			fallback.ToHashSet(),
			[.. files.Select(path => new PlacedFile(Interlocked.Increment(ref _ids), path))]);
}
