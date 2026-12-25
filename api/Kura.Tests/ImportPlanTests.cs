using Kura.Data;
using Kura.Folders;

namespace Kura.Tests;

public sealed class ImportPlanTests
{
	private const int GenshinImpact = 1;
	private const int HuTao = 2;
	private const int Swimsuit = 3;

	private static readonly ImportPlan Plan = new(
	[
		new PlannedFolder("genshin", new HashSet<int> { GenshinImpact }, RatingSet.None, Inbox: false),
		new PlannedFolder("genshin/hutao", new HashSet<int> { HuTao }, RatingSet.None, Inbox: false),
		new PlannedFolder("genshin/hutao/_lewd", new HashSet<int>(), RatingSet.Questionable | RatingSet.Explicit, Inbox: false),
		new PlannedFolder("genshin/hutao/_lewd/swimsuit", new HashSet<int> { Swimsuit }, RatingSet.None, Inbox: false),
		new PlannedFolder("genshin/_tosort", new HashSet<int>(), RatingSet.None, Inbox: true),
		new PlannedFolder("genshin/_tosort/batch", new HashSet<int> { Swimsuit }, RatingSet.None, Inbox: false),
		new PlannedFolder("", new HashSet<int>(), RatingSet.General, Inbox: true),
	]);

	[Fact]
	public void A_folder_gives_its_own_tags_and_its_parents_and_the_nearest_ratings()
	{
		var lewd = Plan.For("genshin/hutao/_lewd/swimsuit");

		Assert.Equal([GenshinImpact, HuTao, Swimsuit], lewd.Tags.Order());
		Assert.Equal(RatingSet.Questionable | RatingSet.Explicit, lewd.Ratings);
		Assert.True(lewd.Sorted);
		Assert.Equal(RatingSet.General, Plan.For("genshin/hutao").Ratings);
		Assert.Equal([GenshinImpact, HuTao], Plan.For("genshin/hutao/unplanned").Tags.Order());
	}

	[Fact]
	public void An_image_is_sorted_only_when_the_folder_its_directly_in_gives_it_something()
	{
		Assert.True(Plan.For("genshin/hutao").Sorted);
		Assert.True(Plan.For("genshin/hutao/_lewd").Sorted);
		Assert.False(Plan.For("genshin/hutao/unplanned").Sorted);
		Assert.False(Plan.For("genshin/hutao/_lewd/unplanned").Sorted);
	}

	[Fact]
	public void An_inbox_folder_keeps_the_folders_inside_it_in_the_inbox_but_the_librarys_own_folder_only_its_loose_files()
	{
		Assert.False(Plan.For("genshin/_tosort/batch").Sorted);
		Assert.Equal([GenshinImpact, Swimsuit], Plan.For("genshin/_tosort/batch").Tags.Order());
		Assert.True(Plan.For("genshin").Sorted);
	}

	[Fact]
	public void An_image_in_several_folders_gets_all_their_tags_and_is_sorted_if_any_of_them_is()
	{
		var copies = Plan.ForFiles(["genshin/_tosort/a.png", "genshin/hutao/a.png", "genshin/zhongli/a.png"]);

		Assert.Equal([GenshinImpact, HuTao], copies.Tags.Order());
		Assert.True(copies.Sorted);
		Assert.False(Plan.ForFiles(["genshin/_tosort/a.png", "a.png"]).Sorted);
	}

	[Theory]
	[InlineData(RatingSet.Questionable | RatingSet.Explicit, Rating.Questionable)]
	[InlineData(RatingSet.Explicit, Rating.Explicit)]
	[InlineData(RatingSet.None, Rating.Unrated)]
	public void A_folder_with_several_ratings_gives_the_lowest(RatingSet ratings, Rating given) =>
		Assert.Equal(given, Ratings.Lowest(ratings));
}
