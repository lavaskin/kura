using Kura.Data;
using Kura.Http;
using Kura.Models;
using Kura.Search;
using Microsoft.AspNetCore.Http;

namespace Kura.Tests;

public sealed class SearchParserTests
{
	private const long Megabyte = 1024 * 1024;

	public static TheoryData<string, Condition> Terms => new()
	{
		{ "Hu_Tao", new TagCondition("Hu_Tao") },
		{ "character:hu_tao", new TagCondition("character:hu_tao") },
		{ "\"character: hu tao\"", new TagCondition("character: hu tao") },
		{ @"\m/", new TagCondition(@"\m/") },
		{ "\"long hair\"", new TagCondition("long hair") },
		{ "long_*", new WildcardCondition("long_*") },
		{ "*", new WildcardCondition("*") },
		{ "\"character: hu*\"", new WildcardCondition("character: hu*") },
		{ "Rating:Q,e", new RatingCondition([Rating.Questionable, Rating.Explicit]) },
		{ "rating:sensitive", new RatingCondition([Rating.Sensitive]) },
		{ "rating:none", new RatingCondition([Rating.Unrated]) },
		{ "rating:unrated", new RatingCondition([Rating.Unrated]) },
		{ "inbox", new ArchivedCondition(false) },
		{ "archived", new ArchivedCondition(true) },
		{ "Duplicates", new DuplicatesCondition() },
		{ "suggestions", new SuggestionsCondition() },
		{ "type:animation,video", new MediaCondition([MediaType.Animation, MediaType.Video]) },
		{ "type:picture", new MediaCondition([MediaType.Image]) },
		{ "width:>2000", new NumberCondition(NumberField.Width, 2001, null) },
		{ "width:>=2000", new NumberCondition(NumberField.Width, 2000, null) },
		{ "height:<=1080", new NumberCondition(NumberField.Height, null, 1080) },
		{ "width:=1920", new NumberCondition(NumberField.Width, 1920, 1920) },
		{ "width:1920", new NumberCondition(NumberField.Width, 1920, 1920) },
		{ "width:1000..2000", new NumberCondition(NumberField.Width, 1000, 2000) },
		{ "width:1000..", new NumberCondition(NumberField.Width, 1000, null) },
		{ "width:..2000", new NumberCondition(NumberField.Width, null, 2000) },
		{ "tagcount:<3", new NumberCondition(NumberField.TagCount, null, 2) },
		{ "size:>5mb", new NumberCondition(NumberField.Size, 5 * Megabyte + 1, null) },
		{ "size:<=500KB", new NumberCondition(NumberField.Size, null, 500 * 1024) },
		{ "size:1.5m..2mb", new NumberCondition(NumberField.Size, 3 * Megabyte / 2, 2 * Megabyte) },
		{ "size:<1g", new NumberCondition(NumberField.Size, null, (1024 * Megabyte) - 1) },
		{ "size:1.5kb", new NumberCondition(NumberField.Size, 1536, 1536) },
		{ "folder:genshin/hutao", new FolderCondition("genshin/hutao") },
		{ "folder:\"Blue Archive/asuna/\"", new FolderCondition("Blue Archive/asuna") },
		{ "folder:\"./minah/Nov26 Tsun\"", new FolderCondition("minah/Nov26 Tsun") },
		{ "folder:\"say \\\"hi\\\" \\\\ bye\"", new FolderCondition("say \"hi\" \\ bye") },
		{ "set:any", new SetCondition(true) },
		{ "file:hu_tao", new FileCondition("hu_tao") },
		{ "File:*.PNG", new FileCondition("*.PNG") },
		{ "\"file:img_*\"", new FileCondition("img_*") },
		{ "Set:None", new SetCondition(false) },
	};

	[Theory]
	[MemberData(nameof(Terms))]
	public void Each_term_reads_as_what_it_finds(string typed, Condition condition)
	{
		var search = SearchParser.Parse(typed);

		var term = Assert.Single(search.Terms);
		Assert.Equal(typed, term.Text);
		Assert.Equal(TermMode.Required, term.Mode);
		Assert.Equivalent(condition, term.Condition, strict: true);
		Assert.Null(search.Order);
	}

	[Fact]
	public void Terms_split_on_spaces_outside_quotes_and_each_can_be_excluded_or_one_of_either()
	{
		var search = SearchParser.Parse("  hu_tao -swimsuit ~raiden_shogun\t~yae_miko -rating:e ~type:video ~inbox -\"folder:a b\" ~file:*.gif  ");

		Assert.Equal(
			[
				("hu_tao", TermMode.Required),
				("-swimsuit", TermMode.Excluded),
				("~raiden_shogun", TermMode.Either),
				("~yae_miko", TermMode.Either),
				("-rating:e", TermMode.Excluded),
				("~type:video", TermMode.Either),
				("~inbox", TermMode.Either),
				("-\"folder:a b\"", TermMode.Excluded),
				("~file:*.gif", TermMode.Either),
			],
			search.Terms.Select(t => (t.Text, t.Mode)));
		Assert.Equivalent(new FolderCondition("a b"), search.Terms[^2].Condition, strict: true);
		Assert.Empty(SearchParser.Parse(null).Terms);
		Assert.Empty(SearchParser.Parse("   ").Terms);
	}

	[Theory]
	[InlineData("order:added_asc", ImageSort.Oldest)]
	[InlineData("Order:Resolution", ImageSort.Resolution)]
	public void An_order_sets_the_order_rather_than_filtering(string typed, ImageSort order)
	{
		var search = SearchParser.Parse($"hu_tao {typed}");

		Assert.Equal(order, search.Order);
		Assert.Equal(["hu_tao"], search.Terms.Select(t => t.Text));
	}

	[Theory]
	[InlineData("rating:x", "rating:x")]
	[InlineData("rating:q,x", "x in rating:q,x")]
	[InlineData("rating:", "rating:")]
	[InlineData("order:sideways", "order:sideways")]
	[InlineData("-order:size", "-order:size")]
	[InlineData("order:size order:random", "order:random")]
	[InlineData("width:abc", "width:abc")]
	[InlineData("width:..", "width:..")]
	[InlineData("width:1.5", "width:1.5")]
	[InlineData("width:2000..1000", "width:2000..1000")]
	[InlineData("width:>99999999999999999999", "width:>99999999999999999999")]
	[InlineData("tagcount:<0", "tagcount:<0")]
	[InlineData("size:5tb", "size:5tb")]
	[InlineData("size:1.5", "size:1.5")]
	[InlineData("size:1.1kb..1.1kb", "size:1.1kb..1.1kb")]
	[InlineData("folder:\"/\"", "folder:\"/\"")]
	[InlineData("folder:\"blue archive", "folder:\"blue archive")]
	[InlineData("set:any,none", "set:any,none")]
	[InlineData("file:\" \"", "file:\" \"")]
	[InlineData("-file:genshin/a.png", "-file:genshin/a.png")]
	[InlineData("hu_tao -", "-")]
	[InlineData("\"\"", "\"\"")]
	[InlineData("--swimsuit", "--swimsuit")]
	[InlineData("-~swimsuit", "-~swimsuit")]
	public void A_term_kura_cant_read_is_refused_naming_it(string typed, string named)
	{
		var refused = Assert.Throws<RefusedException>(() => SearchParser.Parse(typed));

		Assert.Equal(StatusCodes.Status400BadRequest, refused.Status);
		Assert.Contains(named, refused.Message);
	}
}
