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
	public void A_character_with_no_series_gets_a_top_level_folder_of_its_own_chosen_as_a_series_is_and_several_with_none_go_in_unsorted()
	{
		var places = Make(
		[
			Image([], [Ubel], "chaesu/a.png"),
			Image([], [Ubel], "chaesu/Nov26/b.png"),
			Image([], [Yae], "chaesu/c.png"),
			Image([], [Yae], "chaesu/d.png"),
			Image([], [Yae], "yae/e.png"),
			Image([Frieren], [Ubel], "frieren/f.png"),
		]);

		Assert.Equal("chaesu", places.Of(Image([], [Ubel], "chaesu/_lewd/g.png")));
		Assert.Equal("chaesu", places.FolderOfAlone(Yae));
		Assert.Equal("tifa lockhart", places.FolderOfAlone(Tifa));
		Assert.Equal(Places.Unsorted, places.Of(Image([], [Ubel, Yae], "chaesu/h.png")));
		Assert.Equal("frieren/ubel", places.Of(Image([Frieren], [Ubel], "chaesu/i.png")));
	}

	[Fact]
	public void A_top_level_folder_named_after_one_of_a_series_characters_isnt_the_series_folder_so_the_series_gets_its_own_with_the_characters_inside_it()
	{
		var places = Make(
		[
			Image([Frieren], [Ubel], "ubel/a.png"),
			Image([Frieren], [Ubel], "ubel/costume/b.png"),
			Image([Ff7], [Tifa], "tifa lockhart/c.png"),
			Image([Ff7], [Tifa], "tifa lockhart/d.png"),
			Image([Ff7], [], "ff7/e.png"),
			Image([GenshinImpact], [GenshinImpact], "genshin impact/f.png"),
		]);

		Assert.Equal("frieren/ubel", places.Of(Image([Frieren], [Ubel], "ubel/g.png")));
		Assert.Equal("ff7/tifa lockhart", places.Of(Image([Ff7], [Tifa], "tifa lockhart/h.png")));
		Assert.Equal("genshin impact", places.FolderOf(GenshinImpact));
	}

	[Fact]
	public void With_levels_that_stand_on_their_own_only_the_first_makes_a_place()
	{
		var places = Make([Image([GenshinImpact], [Raiden], "genshin/raiden/a.png")], second: false);

		Assert.Equal("genshin", places.Of(Image([GenshinImpact], [Raiden], "genshin/raiden/b.png")));
		Assert.Equal(Places.Unsorted, places.Of(Image([], [Raiden], "genshin/raiden/c.png")));
		Assert.Equal("raiden shogun", Make([Image([GenshinImpact], [Raiden], "raiden shogun/d.png")], second: false).FolderOf(GenshinImpact));
	}

	[Fact]
	public void A_tags_folder_is_the_one_holding_most_of_its_archived_images_at_its_level()
	{
		var places = Make(
		[
			Image([GenshinImpact], [Raiden], "genshin/raiden/a.png"),
			Image([GenshinImpact], [Raiden], "genshin/raiden/b.png"),
			Image([GenshinImpact], [Raiden], "mihoyo/raiden/c.png"),
			Image([GenshinImpact], [Raiden], "genshin/raiden_shogun/d.png"),
			Image([Ff7], [Tifa], "ff7/tifa/e.png"),
			Image([Ff7], [Tifa], "final fantasy vii/tifa/f.png"),
		]);

		Assert.Equal("genshin", places.FolderOf(GenshinImpact));
		Assert.Equal("genshin/raiden", places.FolderOf(GenshinImpact, Raiden));
		Assert.Equal("final fantasy vii", places.FolderOf(Ff7));
	}

	[Fact]
	public void Images_of_several_series_or_characters_and_inbox_and_kind_folders_never_make_a_tags_folder()
	{
		var places = Make(
			[
				Image([GenshinImpact], [Raiden], "genshin/raiden/a.png"),
				Image([GenshinImpact], [Raiden, Yae], "genshin/yae/b.png"),
				Image([GenshinImpact], [Raiden, Yae], "genshin/yae/c.png"),
				Image([GenshinImpact], [Yae], "genshin/_tosort/d.png"),
				Image([GenshinImpact], [Yae], "genshin/_tosort/e.png"),
				Image([GenshinImpact, Ff7], [], "ff7/f.png"),
				Image([Frieren], [Ubel], "frieren/_lewd/g.png"),
				Image([Ff7], [], $"{Places.Unsorted}/h.png"),
			],
			inbox: folder => folder.EndsWith("_tosort", StringComparison.Ordinal),
			kinds: ["_lewd"]);

		Assert.Equal("genshin/raiden", places.FolderOf(GenshinImpact, Raiden));
		Assert.Equal("genshin/yae miko", places.FolderOf(GenshinImpact, Yae));
		Assert.Equal("final fantasy vii", places.FolderOf(Ff7));
		Assert.Equal("frieren/ubel", places.FolderOf(Frieren, Ubel));
	}

	[Fact]
	public void A_character_whose_images_are_mostly_loose_in_its_series_folder_has_no_folder_yet_regression_a_costume_folder_beside_them_took_them_all()
	{
		var places = Make(
		[
			Image([Frieren], [Ubel], "frieren/a.png"),
			Image([Frieren], [Ubel], "frieren/b.png"),
			Image([Frieren], [Ubel], "frieren/beach/c.png"),
			Image([GenshinImpact], [Raiden], "genshin/d.png"),
			Image([GenshinImpact], [Raiden], "genshin/drunkard/e.png"),
			Image([GenshinImpact], [Raiden], "genshin/drunkard/f.png"),
			Image([GenshinImpact], [Yae], "genshin/g.png"),
			Image([GenshinImpact], [Yae], "genshin/yae miko/h.png"),
		]);

		Assert.Equal("frieren/ubel", places.FolderOf(Frieren, Ubel));
		Assert.Equal("genshin/drunkard", places.FolderOf(GenshinImpact, Raiden));
		Assert.Equal("genshin/yae miko", places.FolderOf(GenshinImpact, Yae));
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
			inbox ?? (_ => false),
			folder => kinds?.Contains(LibraryFolders.NameOf(folder)) != true && inbox?.Invoke(folder) != true,
			second ? ["series", "character"] : ["series"]);

	private static ArchivedImage Image(int[] first, int[] second, params string[] files) =>
		new(Interlocked.Increment(ref _ids), first.ToHashSet(), second.ToHashSet(), [.. files.Select(path => new PlacedFile(Interlocked.Increment(ref _ids), path))]);
}
