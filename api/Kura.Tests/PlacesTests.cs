using Kura.Folders;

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
		Assert.Equal("yae miko", places.FolderOfAlone(Yae));
		Assert.Equal(Places.Unsorted, places.Of(Image([], [Ubel, Yae], "chaesu/g.png")));
		Assert.Equal("frieren/ubel", places.Of(Image([Frieren], [Ubel], "chaesu/h.png")));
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

		Assert.Equal("genshin/raiden", places.FolderOf(GenshinImpact, Raiden));
		Assert.Equal("Final Fantasy VII/tifa", places.FolderOf(Ff7, Tifa));
		Assert.Equal("blue archive/mari", places.FolderOf(BlueArchive, Mari));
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

		Assert.Equal("frieren/ubel", places.FolderOf(Frieren, Ubel));
		Assert.Equal("genshin/yae miko", places.FolderOf(GenshinImpact, Yae));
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
		Assert.Equal("final fantasy vii/tifa lockhart", places.FolderOf(Ff7, Tifa));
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
			inbox: folder => folder.Contains("_tosort", StringComparison.Ordinal),
			kinds: ["_lewd"]);

		Assert.Equal("genshin/raiden", places.FolderOf(GenshinImpact, Raiden));
		Assert.Equal("genshin/yae miko", places.FolderOf(GenshinImpact, Yae));
		Assert.Equal("final fantasy vii", places.FolderOf(Ff7));
		Assert.Equal("frieren/ubel", places.FolderOf(Frieren, Ubel));
		Assert.Empty(places.Renames());
	}

	[Fact]
	public void A_tag_with_no_folder_gets_one_named_after_it_and_a_characters_goes_inside_its_series()
	{
		var places = Make([Image([GenshinImpact], [Raiden], "genshin/raiden/a.png")]);

		Assert.Equal("genshin/yao yao", places.FolderOf(GenshinImpact, YaoYao));
		Assert.Equal("final fantasy vii/tifa lockhart", places.FolderOf(Ff7, Tifa));
	}

	[Fact]
	public void A_new_folder_is_never_unsorted_an_inbox_folder_or_a_kind_of_folder_regression_a_series_named_unsorted_made_unsorted_its_folder()
	{
		var places = Make(
			[Image([Frieren], [Ubel], "frieren/ubel/a.png"), Image([UnsortedSeries], [Ubel], $"{Places.Unsorted}/b.png")],
			inbox: folder => folder == "inbox",
			kinds: ["lewd"]);

		Assert.Equal("unsorted (series)", places.FolderOf(UnsortedSeries));
		Assert.Equal("unsorted (series)/ubel", places.FolderOf(UnsortedSeries, Ubel));
		Assert.Equal("inbox (series)", places.FolderOf(InboxSeries));
		Assert.Equal("frieren/lewd (character)", places.FolderOf(Frieren, LewdCharacter));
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
		var moves = TidyPlan.Moves(Make([raiden], inbox: folder => folder == "_tosort"), [raiden]);

		Assert.Equal(
			[("_tosort/a.png", "genshin/raiden"), ("genshin/raiden/_lewd/a.png", "genshin/raiden")],
			moves.Select(move => (move.From, move.To)));
	}

	[Fact]
	public void The_folders_left_empty_are_those_whose_every_entry_moves_out_or_is_left_empty_too_but_never_an_inbox()
	{
		var moves = new List<PlannedMove>
		{
			new(1, 1, "genshin/raiden/_lewd/a.png", "genshin/raiden"),
			new(2, 2, "genshin/raiden/bikini-four/b.png", "genshin/raiden"),
			new(3, 3, "minah/_lewd/c.png", Places.Unsorted),
			new(4, 4, "minah/d.png", Places.Unsorted),
			new(5, 5, "_tosort/e.png", "genshin/raiden"),
		};
		var disk = new Dictionary<string, IReadOnlyCollection<string>>
		{
			["genshin"] = ["raiden"],
			["genshin/raiden"] = ["_lewd", "bikini-four", "e.png"],
			["genshin/raiden/_lewd"] = ["a.png"],
			["genshin/raiden/bikini-four"] = ["b.png", "notes.txt"],
			["minah"] = ["_lewd", "d.png"],
			["minah/_lewd"] = ["c.png"],
			["_tosort"] = ["e.png"],
		};

		Assert.Equal(["genshin/raiden/_lewd", "minah", "minah/_lewd"], TidyPlan.LeftEmpty(moves, disk.GetValueOrDefault, folder => folder == "_tosort"));
		Assert.Equal(["unsorted"], TidyPlan.NewFolders(moves, disk.ContainsKey, _ => false));
	}

	[Fact]
	public void A_folder_with_a_file_in_its_way_is_listed_as_that_rather_than_as_new_regression_the_summary_promised_a_folder_it_couldnt_make()
	{
		var moves = new List<PlannedMove>
		{
			new(1, 1, "_tosort/a.png", "genshin/klee"),
			new(2, 2, "_tosort/b.png", "genshin/klee"),
			new(3, 3, "_tosort/c.png", "ff7/tifa lockhart"),
			new(4, 4, "_tosort/d.png", "genshin/raiden"),
		};
		string[] folders = ["genshin"];
		string[] files = ["genshin/klee", "ff7"];

		Assert.Equal(["genshin/raiden"], TidyPlan.NewFolders(moves, folders.Contains, files.Contains));
		Assert.Equal(["ff7", "genshin/klee"], TidyPlan.InTheWay(moves, files.Contains));
	}

	private static Places Make(
		IReadOnlyList<ArchivedImage> archived,
		bool second = true,
		Func<string, bool>? inbox = null,
		IReadOnlyCollection<string>? kinds = null) =>
		new(
			archived,
			Names,
			Aliases,
			inbox ?? (_ => false),
			folder => kinds?.Contains(LibraryFolders.NameOf(folder)) != true && inbox?.Invoke(folder) != true,
			second ? ["series", "character"] : ["series"]);

	private static ArchivedImage Image(int[] first, int[] second, params string[] files) =>
		new(Interlocked.Increment(ref _ids), first.ToHashSet(), second.ToHashSet(), [.. files.Select(path => new PlacedFile(Interlocked.Increment(ref _ids), path))]);
}
