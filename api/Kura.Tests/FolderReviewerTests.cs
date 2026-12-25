using Kura.Data;
using Kura.Folders;
using Kura.Tags;

namespace Kura.Tests;

public sealed class FolderReviewerTests
{
	private const int Series = 2;
	private const int Character = 3;
	private const int General = 4;

	private static readonly Dictionary<string, PlannedTag> Existing = new()
	{
		["hu_tao"] = new PlannedTag(10, "hu_tao", Character),
		["hutao"] = new PlannedTag(10, "hu_tao", Character),
	};

	private static readonly FolderReviewer Reviewer = new(General, name => Existing.GetValueOrDefault(name), name => !name.StartsWith('-'));

	private static Review Review(
		IReadOnlyList<int> levels,
		bool nested,
		string[] folders,
		Dictionary<string, NameDecision>? names = null,
		Dictionary<string, ChosenGives>? corrections = null) =>
		Reviewer.Review([LibraryFolders.Root, .. folders], new ImportChoices(levels, nested, names ?? [], corrections ?? []));

	private static Dictionary<string, string> Tags(Review review) =>
		review.Folders.ToDictionary(f => f.Path, f => Described(f.Gives));

	private static string Described(FolderGives gives) => string.Join(
		" ",
		[
			.. gives.Tags.Select(t => $"{(t.Id is null ? "new " : "")}{t.CategoryId}:{t.Name}"),
			.. gives.Ratings == RatingSet.None ? Array.Empty<string>() : [$"rated {gives.Ratings}"],
			.. gives.Inbox ? ["inbox"] : Array.Empty<string>(),
		]);

	private static ChosenGives Typed(params string[] tags) => new([.. tags.Select(t => new TypedTag(t, null))], RatingSet.None, false);

	[Fact]
	public void Folders_at_the_levels_suggest_tags_in_their_categories_matching_existing_tags_and_deeper_ones_in_the_default()
	{
		var tags = Tags(Review([Series, Character], true, ["blue archive", "blue archive/asuna", "genshin", "genshin/hutao", "genshin/hutao/funeral", "toyota", "toyota/supra"]));

		Assert.Equal($"new {Series}:blue_archive", tags["blue archive"]);
		Assert.Equal($"new {Character}:asuna", tags["blue archive/asuna"]);
		Assert.Equal($"{Character}:hu_tao", tags["genshin/hutao"]);
		Assert.Equal($"new {General}:funeral", tags["genshin/hutao/funeral"]);
		Assert.Equal($"new {Character}:supra", tags["toyota/supra"]);
	}

	[Fact]
	public void Tidys_unsorted_folder_suggests_no_tag_though_a_folder_inside_it_does_regression_the_review_suggested_a_series_named_unsorted()
	{
		var review = Review([Series, Character], true, [Places.Unsorted, $"{Places.Unsorted}/sketches"]);
		var tags = Tags(review);

		Assert.Equal(("", FolderOrigin.Unsorted), (tags[Places.Unsorted], review.Folders.Single(f => f.Path == Places.Unsorted).Origin));
		Assert.Equal($"new {General}:sketches", tags[$"{Places.Unsorted}/sketches"]);
	}

	[Fact]
	public void With_no_levels_every_folder_suggests_a_tag_in_the_default_category_except_dates_and_numbers()
	{
		var tags = Tags(Review([], true, ["reactions", "reactions/cats", "2023", "2023/2023-06-12", "2023/2023-06-12 kyoto trip", "_render"]));

		Assert.Equal($"new {General}:reactions", tags["reactions"]);
		Assert.Equal($"new {General}:cats", tags["reactions/cats"]);
		Assert.Equal("", tags["2023"]);
		Assert.Equal("", tags["2023/2023-06-12"]);
		Assert.Equal($"new {General}:2023-06-12_kyoto_trip", tags["2023/2023-06-12 kyoto trip"]);
		Assert.Equal($"new {General}:render", tags["_render"]);
	}

	[Fact]
	public void A_nested_level_inside_a_folder_without_the_level_aboves_tag_suggests_the_default_category()
	{
		var tags = Tags(Review([Series, Character], true, ["2023", "2023/asuna", "genshin", "genshin/hutao"]));
		var standing = Tags(Review([Series, Character], false, ["2023", "2023/asuna"]));

		Assert.Equal($"new {General}:asuna", tags["2023/asuna"]);
		Assert.Equal($"{Character}:hu_tao", tags["genshin/hutao"]);
		Assert.Equal($"new {Character}:asuna", standing["2023/asuna"]);
	}

	[Fact]
	public void A_folder_named_after_its_siblings_joined_by_any_joiner_suggests_each_of_their_tags()
	{
		var tags = Tags(Review(
			[Series, Character],
			true,
			[
				"genshin", "genshin/hutao", "genshin/zhongli", "genshin/raiden", "genshin/yae", "genshin/ayaka",
				"genshin/hutao_zhongli", "genshin/Raiden & Hutao", "genshin/raiden and yae", "genshin/yae + ayaka", "genshin/ayaka, zhongli",
				"genshin/long hair",
			]));

		Assert.Equal($"{Character}:hu_tao new {Character}:zhongli", tags["genshin/hutao_zhongli"]);
		Assert.Equal($"new {Character}:raiden {Character}:hu_tao", tags["genshin/Raiden & Hutao"]);
		Assert.Equal($"new {Character}:raiden new {Character}:yae", tags["genshin/raiden and yae"]);
		Assert.Equal($"new {Character}:yae new {Character}:ayaka", tags["genshin/yae + ayaka"]);
		Assert.Equal($"new {Character}:ayaka new {Character}:zhongli", tags["genshin/ayaka, zhongli"]);
		Assert.Equal($"new {Character}:long_hair", tags["genshin/long hair"]);
	}

	[Fact]
	public void A_joined_name_whose_part_is_itself_joined_gets_that_parts_tags_though_it_comes_first()
	{
		var tags = Tags(Review([Series, Character], true, ["genshin", "genshin/ayaka", "genshin/ayaka_hutao_zhongli", "genshin/hutao", "genshin/hutao_zhongli", "genshin/zhongli"]));

		Assert.Equal($"new {Character}:ayaka {Character}:hu_tao new {Character}:zhongli", tags["genshin/ayaka_hutao_zhongli"]);
	}

	[Fact]
	public void Sibling_folders_whose_names_are_alike_are_both_reviewed_rather_than_failing_the_review()
	{
		var review = Review([Series, Character], true, ["Genshin", "genshin", "genshin/hu tao", "genshin/hu_tao"]);

		Assert.Equal(["Genshin", "genshin", "genshin/hu tao", "genshin/hu_tao"], review.Folders.Select(f => f.Path).Where(path => path != LibraryFolders.Root).Order(StringComparer.Ordinal));
		Assert.Equal($"new {Series}:genshin", Described(review.Names.Single(n => n.Key == "genshin").Suggested));
	}

	[Fact]
	public void A_repeated_name_at_a_nested_level_starts_as_different_in_each_and_is_qualified_with_its_parents_tag_and_any_other_as_the_same_everywhere_giving_nothing_until_decided()
	{
		string[] folders = ["blue archive", "blue archive/mari", "blue archive/_lewd", "evangelion", "evangelion/mari", "genshin", "genshin/hutao", "genshin/hutao/_lewd", "genshin/raiden", "genshin/raiden/_lewd", "hsr", "hsr/robin", "one piece", "one piece/robin"];

		var review = Review([Series, Character], true, folders);
		var names = review.Names.ToDictionary(n => n.Key);
		var tags = Tags(review);
		var same = Tags(Review([Series, Character], true, folders, new() { ["mari"] = new NameDecision(true, Typed("mari")) }));
		var toggled = Tags(Review([Series, Character], true, folders, new() { ["mari"] = new NameDecision(true, null) }));
		var corrected = Tags(Review([Series, Character], true, folders, corrections: new() { ["hsr"] = Typed("honkai_star_rail") }));

		Assert.Equal(["_lewd", "mari", "robin"], review.Names.Select(n => n.Key));
		Assert.False(names["mari"].Same);
		Assert.True(names["_lewd"].Same);
		Assert.Equal($"new {Character}:mari_(blue_archive)", tags["blue archive/mari"]);
		Assert.Equal($"new {Character}:mari_(evangelion)", tags["evangelion/mari"]);
		Assert.False(names["_lewd"].Decided);
		Assert.Equal($"new {General}:lewd", Described(names["_lewd"].Suggested));
		Assert.Equal("", tags["genshin/hutao/_lewd"]);
		Assert.Equal(FolderOrigin.Undecided, review.Folders.Single(f => f.Path == "blue archive/_lewd").Origin);
		Assert.Equal($"new {Character}:mari", same["evangelion/mari"]);
		Assert.Equal("", toggled["evangelion/mari"]);
		Assert.Equal($"new {Character}:robin_(honkai_star_rail)", corrected["hsr/robin"]);
	}

	[Fact]
	public void A_name_starts_as_the_same_everywhere_in_four_folders_or_more_or_when_the_levels_stand_on_their_own()
	{
		string[] four = ["a", "a/mari", "b", "b/mari", "c", "c/mari", "d", "d/mari"];

		Assert.True(Review([Series, Character], true, four).Names.Single().Same);
		Assert.False(Review([Series, Character], true, four[..6]).Names.Single().Same);
		Assert.True(Review([Series, Character], false, four[..6]).Names.Single().Same);
	}

	[Fact]
	public void A_name_the_same_everywhere_suggests_its_tag_in_the_category_of_the_level_most_of_its_folders_are_at_and_the_folders_inside_it_wait_for_it_to_be_decided()
	{
		string[] folders = ["frieren", "frieren/fern", "frieren/frieren", "_lewd", "genshin", "genshin/_lewd", "genshin/hutao", "genshin/hutao/_lewd", "genshin/raiden", "genshin/raiden/_lewd"];

		var review = Review([Series, Character], true, folders);
		var names = review.Names.ToDictionary(n => n.Key);
		var tags = Tags(review);
		var decided = Tags(Review([Series, Character], true, folders, new() { ["frieren"] = new NameDecision(true, Typed("frieren")) }));

		Assert.Equal($"new {Series}:frieren", Described(names["frieren"].Suggested));
		Assert.Equal($"new {General}:lewd", Described(names["_lewd"].Suggested));
		Assert.Equal(("", ""), (tags["frieren"], tags["frieren/fern"]));
		Assert.Equal(($"new {Series}:frieren", $"new {Character}:fern"), (decided["frieren"], decided["frieren/fern"]));
	}

	[Fact]
	public void A_name_decided_once_gives_every_folder_with_it_and_a_correction_wins_over_it()
	{
		var lewd = new ChosenGives([], RatingSet.Questionable | RatingSet.Explicit, false);
		var explicitOnly = new ChosenGives([], RatingSet.Explicit, false);
		var toSort = new ChosenGives([], RatingSet.None, true);

		var review = Review(
			[Series, Character],
			true,
			["_tosort", "_tosort/8_30_26_batch", "genshin", "genshin/_tosort", "genshin/hutao", "genshin/hutao/_lewd", "minah", "minah/_lewd"],
			new() { ["_lewd"] = new NameDecision(true, lewd), ["_tosort"] = new NameDecision(true, toSort) },
			new() { ["minah/_lewd"] = explicitOnly });
		var folders = review.Folders.ToDictionary(f => f.Path);
		var tags = Tags(review);

		Assert.True(folders[LibraryFolders.Root].Gives.Inbox);
		Assert.Equal("rated Questionable, Explicit", tags["genshin/hutao/_lewd"]);
		Assert.Equal(("rated Explicit", FolderOrigin.Corrected), (tags["minah/_lewd"], folders["minah/_lewd"].Origin));
		Assert.Equal("inbox", tags["genshin/_tosort"]);
		Assert.Equal(("", FolderOrigin.InInbox), (tags["_tosort/8_30_26_batch"], folders["_tosort/8_30_26_batch"].Origin));
	}

	[Fact]
	public void Folders_inside_an_inbox_folder_or_one_whose_name_isnt_decided_suggest_nothing_even_with_a_repeated_name_until_the_name_is_decided()
	{
		string[] folders = ["_tosort", "_tosort/batch", "genshin", "genshin/_tosort", "genshin/_tosort/batch"];
		var toSort = new NameDecision(true, new ChosenGives([], RatingSet.None, true));
		var batch = new NameDecision(true, new ChosenGives([new TypedTag("batch", General)], RatingSet.None, false));

		var undecided = Tags(Review([Series, Character], true, folders, new() { ["_tosort"] = toSort }));
		var decided = Tags(Review([Series, Character], true, folders, new() { ["_tosort"] = toSort, ["batch"] = batch }));

		var neither = Review([Series, Character], true, ["_tosort", "_tosort/8_30_26_batch", "genshin", "genshin/_tosort"]).Folders.ToDictionary(f => f.Path);

		Assert.Equal("", undecided["_tosort/batch"]);
		Assert.Equal("", undecided["genshin/_tosort/batch"]);
		Assert.Equal($"new {General}:batch", decided["genshin/_tosort/batch"]);
		Assert.Equal((FolderOrigin.InUndecided, 0), (neither["_tosort/8_30_26_batch"].Origin, neither["_tosort/8_30_26_batch"].Gives.Tags.Count));
	}

	[Fact]
	public void A_corrected_folder_changes_what_the_folders_inside_it_suggest_and_a_tag_typed_without_a_category_takes_the_folders()
	{
		string[] folders = ["hsr", "hsr/robin", "2023", "2023/kyoto"];

		var tags = Tags(Review(
			[Series, Character],
			true,
			folders,
			corrections: new() { ["hsr"] = Typed("honkai_star_rail"), ["2023"] = new ChosenGives([new TypedTag("year_2023", General)], RatingSet.None, false) }));

		Assert.Equal($"new {Series}:honkai_star_rail", tags["hsr"]);
		Assert.Equal($"new {Character}:robin", tags["hsr/robin"]);
		Assert.Equal($"new {General}:kyoto", tags["2023/kyoto"]);
	}

	[Fact]
	public void A_new_tag_suggested_in_two_categories_is_one_tag_in_the_first_unless_a_correction_or_a_decided_name_says_its_category()
	{
		string[] folders = ["2023", "2023/_supra", "lewd", "toyota", "toyota/supra", "toyota/supra/_lewd", "toyota/_lewd"];
		var suggested = Tags(Review([Series, Character], true, folders));
		var chosen = Tags(Review(
			[Series, Character],
			true,
			folders,
			names: new() { ["_lewd"] = new NameDecision(true, new ChosenGives([new TypedTag("lewd", General)], RatingSet.None, false)) },
			corrections: new() { ["toyota/supra"] = new ChosenGives([new TypedTag("supra", Character)], RatingSet.None, false) }));

		Assert.Equal($"new {General}:supra", suggested["2023/_supra"]);
		Assert.Equal($"new {General}:supra", suggested["toyota/supra"]);
		Assert.Equal($"new {Character}:supra", chosen["2023/_supra"]);
		Assert.Equal($"new {Character}:supra", chosen["toyota/supra"]);
		Assert.Equal($"new {General}:lewd", chosen["lewd"]);
		Assert.Equal($"new {General}:lewd", chosen["toyota/_lewd"]);
	}

	[Fact]
	public void A_saved_same_name_decision_still_applies_when_only_one_folder_still_has_that_name_regression_a_single_remaining_tosort_suggested_a_tag()
	{
		var toSort = new ChosenGives([], RatingSet.None, true);

		var review = Review(
			[Series, Character],
			true,
			["_tosort", "_tosort/batch", "genshin"],
			new() { ["_tosort"] = new NameDecision(true, toSort) });
		var folders = review.Folders.ToDictionary(f => f.Path);

		var saved = Assert.Single(review.Names);
		Assert.Equal(("_tosort", 1, true, true, true), (saved.Key, saved.Folders, saved.Same, saved.Decided, saved.Gives.Inbox));
		Assert.Equal((FolderOrigin.Name, true, 0), (folders["_tosort"].Origin, folders["_tosort"].Gives.Inbox, folders["_tosort"].Gives.Tags.Count));
		Assert.Equal((FolderOrigin.InInbox, 0), (folders["_tosort/batch"].Origin, folders["_tosort/batch"].Gives.Tags.Count));
	}
}
