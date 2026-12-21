using Kura.Tags;

namespace Kura.Tests;

public sealed class TagGraphTests
{
	private const int HuTao = 1;
	private const int GenshinImpact = 2;
	private const int Mihoyo = 3;
	private const int Hutao = 4;
	private const int Bikini = 5;
	private const int Swimsuit = 6;

	[Fact]
	public void A_tag_implies_everything_above_it_across_several_levels_but_not_itself()
	{
		var graph = new TagGraph([new(HuTao, GenshinImpact), new(GenshinImpact, Mihoyo), new(Bikini, Swimsuit)]);

		Assert.Equal([GenshinImpact, Mihoyo], graph.ImpliedBy([HuTao]).Order());
		Assert.Equal([GenshinImpact, Mihoyo, Swimsuit], graph.ImpliedBy([HuTao, Bikini, GenshinImpact]).Order());
		Assert.Empty(graph.ImpliedBy([Mihoyo]));
	}

	[Fact]
	public void The_most_specific_tags_leave_out_those_another_of_them_implies_however_far_up()
	{
		var graph = new TagGraph([new(HuTao, GenshinImpact), new(GenshinImpact, Mihoyo), new(Hutao, GenshinImpact), new(Bikini, Swimsuit)]);

		Assert.Equal([HuTao], graph.MostSpecific([HuTao, GenshinImpact, Mihoyo]).Order());
		Assert.Equal([HuTao], graph.MostSpecific([HuTao, Mihoyo]).Order());
		Assert.Equal([HuTao, Hutao], graph.MostSpecific([HuTao, Hutao, GenshinImpact]).Order());
		Assert.Equal([GenshinImpact, Bikini], graph.MostSpecific([GenshinImpact, Mihoyo, Bikini]).Order());
		Assert.Empty(graph.MostSpecific([]));
	}

	[Fact]
	public void Each_implied_tag_knows_which_of_the_given_tags_imply_it()
	{
		var graph = new TagGraph([new(HuTao, GenshinImpact), new(GenshinImpact, Mihoyo), new(Hutao, GenshinImpact), new(Bikini, Swimsuit)]);

		var implying = graph.Implying([HuTao, Hutao, Mihoyo]);

		Assert.Equal([HuTao, Hutao], implying[GenshinImpact].Order());
		Assert.Equal([HuTao, Hutao], implying[Mihoyo].Order());
		Assert.Empty(implying[Swimsuit]);
	}

	[Fact]
	public void The_tags_a_change_reaches_are_the_tag_and_everything_implying_it() =>
		Assert.Equal(
			[HuTao, GenshinImpact, Hutao],
			new TagGraph([new(HuTao, GenshinImpact), new(Hutao, HuTao), new(GenshinImpact, Mihoyo)]).AndImplying(GenshinImpact).Order());

	[Fact]
	public void An_implication_that_would_close_a_loop_gives_the_loop_it_would_make()
	{
		var graph = new TagGraph([new(HuTao, GenshinImpact), new(GenshinImpact, Mihoyo)]);

		Assert.Equal([Mihoyo, HuTao, GenshinImpact, Mihoyo], graph.LoopIfAdded(new(Mihoyo, HuTao)));
		Assert.Equal([HuTao, HuTao], graph.LoopIfAdded(new(HuTao, HuTao)));
		Assert.Null(graph.LoopIfAdded(new(Bikini, Mihoyo)));
		Assert.Null(graph.LoopIfAdded(new(HuTao, Mihoyo)));
	}

	[Fact]
	public void Merging_moves_the_tags_implications_to_the_other_dropping_any_between_them()
	{
		var graph = new TagGraph([new(Hutao, GenshinImpact), new(Bikini, Hutao), new(HuTao, GenshinImpact), new(Hutao, HuTao)]);

		var merging = graph.Merge(Hutao, HuTao);

		Assert.Null(merging.Loop);
		Assert.Equal([new(Bikini, HuTao)], merging.Moved);
		Assert.Equal(
			[new(Bikini, HuTao), new(HuTao, GenshinImpact)],
			merging.Graph.Implications.OrderBy(i => i.Implies).ThenBy(i => i.Tag));
	}

	[Fact]
	public void Merging_two_tags_with_a_tag_between_them_gives_the_loop_it_would_make()
	{
		var graph = new TagGraph([new(Hutao, GenshinImpact), new(GenshinImpact, HuTao)]);

		Assert.Equal([HuTao, GenshinImpact, HuTao], graph.Merge(Hutao, HuTao).Loop);
	}
}
