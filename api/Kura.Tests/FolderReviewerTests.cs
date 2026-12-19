using Kura.Data;
using Kura.Folders;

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

	private static Review Plan(
		IReadOnlyList<int> levels,
		bool nested,
		string[] folders,
		Dictionary<string, NameDecision>? names = null,
		Dictionary<string, FolderGives>? corrections = null) =>
		Reviewer.Review([LibraryFolders.Root, .. folders], new ImportChoices(levels, nested, names ?? [], corrections ?? []));

	private static Dictionary<string, string> Tags(Review review) =>
		review.Folders.ToDictionary(
			f => f.Path,
			f => string.Join(" ", f.Gives.Tags.Select(t => $"{(t.Id is null ? "new " : "")}{t.CategoryId}:{t.Name}")));

	[Fact]
	public void Folders_at_the_levels_suggest_tags_in_their_categories_matching_existing_tags_and_deeper_ones_in_the_default()
	{
		var tags = Tags(Plan([Series, Character], true, ["blue archive", "blue archive/asuna", "genshin", "genshin/hutao", "genshin/hutao/funeral", "toyota", "toyota/supra"]));

		Assert.Equal($"new {Series}:blue_archive", tags["blue archive"]);
		Assert.Equal($"new {Character}:asuna", tags["blue archive/asuna"]);
		Assert.Equal($"{Character}:hu_tao", tags["genshin/hutao"]);
		Assert.Equal($"new {General}:funeral", tags["genshin/hutao/funeral"]);
		Assert.Equal($"new {Character}:supra", tags["toyota/supra"]);
	}

	[Fact]
	public void With_no_levels_every_folder_suggests_a_tag_in_the_default_category_except_dates_and_numbers()
	{
		var tags = Tags(Plan([], true, ["reactions", "reactions/cats", "2023", "2023/2023-06-12", "2023/2023-06-12 kyoto trip", "_render"]));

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
		var tags = Tags(Plan([Series, Character], true, ["2023", "2023/asuna", "genshin", "genshin/hutao"]));
		var standing = Tags(Plan([Series, Character], false, ["2023", "2023/asuna"]));

		Assert.Equal($"new {General}:asuna", tags["2023/asuna"]);
		Assert.Equal($"{Character}:hu_tao", tags["genshin/hutao"]);
		Assert.Equal($"new {Character}:asuna", standing["2023/asuna"]);
	}

	[Fact]
	public void A_folder_named_after_its_siblings_joined_by_any_joiner_suggests_each_of_their_tags()
	{
		var tags = Tags(Plan(
			[Series, Character],
			true,
			["genshin", "genshin/hutao", "genshin/zhongli", "genshin/raiden", "genshin/hutao_zhongli", "genshin/Raiden & Hutao", "genshin/long hair"]));

		Assert.Equal($"{Character}:hu_tao new {Character}:zhongli", tags["genshin/hutao_zhongli"]);
		Assert.Equal($"new {Character}:raiden {Character}:hu_tao", tags["genshin/Raiden & Hutao"]);
		Assert.Equal($"new {Character}:long_hair", tags["genshin/long hair"]);
	}

	[Fact]
	public void A_repeated_name_at_a_nested_level_starts_as_different_in_each_and_is_qualified_and_any_other_as_the_same_everywhere()
	{
		string[] folders = ["blue archive", "blue archive/mari", "blue archive/_lewd", "evangelion", "evangelion/mari", "genshin", "genshin/hutao", "genshin/hutao/_lewd"];

		var review = Plan([Series, Character], true, folders);
		var names = review.Names.ToDictionary(n => n.Key);
		var tags = Tags(review);
		var same = Tags(Plan([Series, Character], true, folders, new() { ["mari"] = new NameDecision(true, null) }));

		Assert.Equal(["_lewd", "mari"], review.Names.Select(n => n.Key));
		Assert.False(names["mari"].Same);
		Assert.True(names["_lewd"].Same);
		Assert.Equal($"new {Character}:mari_(blue_archive)", tags["blue archive/mari"]);
		Assert.Equal($"new {Character}:mari_(evangelion)", tags["evangelion/mari"]);
		Assert.Equal($"new {General}:lewd", tags["genshin/hutao/_lewd"]);
		Assert.Equal(FolderOrigin.Name, review.Folders.Single(f => f.Path == "blue archive/_lewd").Origin);
		Assert.Equal($"new {Character}:mari", same["evangelion/mari"]);
	}

	[Fact]
	public void A_name_decided_once_gives_every_folder_with_it_and_a_correction_wins_over_it()
	{
		var lewd = new FolderGives([], RatingSet.Questionable | RatingSet.Explicit, false);
		var explicitOnly = new FolderGives([], RatingSet.Explicit, false);
		var toSort = new FolderGives([], RatingSet.None, true);

		var review = Plan(
			[Series, Character],
			true,
			["_tosort", "_tosort/8_30_26_batch", "genshin", "genshin/_tosort", "genshin/hutao", "genshin/hutao/_lewd", "minah", "minah/_lewd"],
			new() { ["_lewd"] = new NameDecision(true, lewd), ["_tosort"] = new NameDecision(true, toSort) },
			new() { ["minah/_lewd"] = explicitOnly });
		var folders = review.Folders.ToDictionary(f => f.Path);

		Assert.True(folders[LibraryFolders.Root].Gives.Inbox);
		Assert.Equal(lewd, folders["genshin/hutao/_lewd"].Gives);
		Assert.Equal((explicitOnly, FolderOrigin.Corrected), (folders["minah/_lewd"].Gives, folders["minah/_lewd"].Origin));
		Assert.True(folders["genshin/_tosort"].Gives.Inbox);
		Assert.Equal((FolderGives.Nothing, FolderOrigin.InInbox), (folders["_tosort/8_30_26_batch"].Gives, folders["_tosort/8_30_26_batch"].Origin));
	}
}
