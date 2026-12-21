using Kura.Tags;

namespace Kura.Tests;

public sealed class TagNamesTests
{
	private const int Make = 1;
	private const int Model = 2;
	private const int BodyStyle = 3;

	private static readonly TagNames Cars = new(new Dictionary<string, int>
	{
		["make"] = Make,
		["brand"] = Make,
		["model"] = Model,
		["body_style"] = BodyStyle,
	});

	[Theory]
	[InlineData("  Toyota Corolla ", "toyota_corolla", null)]
	[InlineData("make:toyota", "toyota", Make)]
	[InlineData("Brand: Alfa  Romeo", "alfa_romeo", Make)]
	[InlineData("MODEL:GR86", "gr86", Model)]
	[InlineData("body style:hatchback", "hatchback", BodyStyle)]
	[InlineData("character:hu_tao", "character:hu_tao", null)]
	[InlineData("re:zero", "re:zero", null)]
	[InlineData(":d", ":d", null)]
	[InlineData("make:", "", Make)]
	[InlineData("make:model:gr86", "model:gr86", Make)]
	public void A_typed_tag_is_lowercase_with_underscores_for_spaces_after_any_of_the_librarys_prefixes(string typed, string name, int? category) =>
		Assert.Equal(new TypedTag(name, category), Cars.Parse(typed));

	[Theory]
	[InlineData("toyota", true)]
	[InlineData("fate/grand_order", true)]
	[InlineData("artist:minah", true)]
	[InlineData("", false)]
	[InlineData("-convertible", false)]
	[InlineData("~toyota", false)]
	[InlineData("gr_*", false)]
	[InlineData("make:toyota", false)]
	[InlineData("brand:toyota", false)]
	[InlineData("inbox", false)]
	[InlineData("archived", false)]
	[InlineData("duplicates", false)]
	[InlineData("rating:g", false)]
	[InlineData("order:fast", false)]
	[InlineData("inboxes", true)]
	[InlineData("sizes:large", true)]
	public void A_tag_name_is_refused_when_a_search_or_one_of_the_librarys_prefixes_would_read_it_as_something_else(string name, bool allowed) =>
		Assert.Equal(allowed, Cars.WhyNot(name) is null);

	[Theory]
	[InlineData("body_style", true)]
	[InlineData("", false)]
	[InlineData("make:model", false)]
	[InlineData("-make", false)]
	[InlineData("ma*ke", false)]
	[InlineData("type", false)]
	[InlineData("folder", false)]
	[InlineData("body_type", true)]
	public void A_category_name_or_prefix_is_refused_when_it_couldnt_be_typed_before_a_tag(string prefix, bool allowed)
	{
		Assert.Equal(allowed, TagNames.WhyNotCategoryName(prefix) is null);
		Assert.Equal(allowed, TagNames.WhyNotPrefix(prefix) is null);
	}
}
