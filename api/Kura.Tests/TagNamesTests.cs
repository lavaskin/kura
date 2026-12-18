using Kura.Data;
using Kura.Tags;

namespace Kura.Tests;

public sealed class TagNamesTests
{
	[Theory]
	[InlineData("  Hu Tao ", "hu_tao", null)]
	[InlineData("character:hu_tao", "hu_tao", TagCategory.Character)]
	[InlineData("Series: Blue  Archive", "blue_archive", TagCategory.Series)]
	[InlineData("copyright:genshin_impact", "genshin_impact", TagCategory.Series)]
	[InlineData("char:raiden_shogun", "raiden_shogun", TagCategory.Character)]
	[InlineData("re:zero", "re:zero", null)]
	[InlineData(":d", ":d", null)]
	[InlineData("artist:", "", TagCategory.Artist)]
	public void A_typed_tag_is_lowercase_with_underscores_for_spaces_after_any_category(string typed, string name, TagCategory? category) =>
		Assert.Equal(new TypedTag(name, category), TagNames.Parse(typed));

	[Theory]
	[InlineData("hu_tao", true)]
	[InlineData("fate/grand_order", true)]
	[InlineData("", false)]
	[InlineData("-swimsuit", false)]
	[InlineData("~raiden_shogun", false)]
	[InlineData("long_*", false)]
	[InlineData("meta:highres", false)]
	[InlineData("art:minah", false)]
	public void A_name_is_refused_when_a_search_or_a_category_would_read_it_as_something_else(string name, bool allowed) =>
		Assert.Equal(allowed, TagNames.WhyNot(name) is null);
}
