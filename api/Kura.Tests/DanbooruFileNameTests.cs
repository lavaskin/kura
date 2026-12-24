using Kura.Data;
using Kura.Suggestions;

namespace Kura.Tests;

public sealed class DanbooruFileNameTests
{
	private const string Md5 = "9d8d3f50f4221ac1f0c1c8a09922a4d7";

	private static readonly DanbooruFileName Reader = new(
	[
		new("genshin_impact", SuggestedCategory.Series, "genshin_impact"),
		new("cyberpunk", SuggestedCategory.Series, "cyberpunk"),
		new("raiden_shogun", SuggestedCategory.Character, "raiden_shogun"),
		new("raiden_shogun", SuggestedCategory.Character, "raiden_ei"),
		new("yae_miko", SuggestedCategory.Character, "yae_miko"),
		new("lucy_(cyberpunk)", SuggestedCategory.Character, "lucy_(cyberpunk)"),
		new("lucy_(fairy_tail)", SuggestedCategory.Character, "lucy_(fairy_tail)"),
		new("no.1_artist", SuggestedCategory.Artist, "no.1_artist"),
	]);

	[Theory]
	[InlineData("raiden_shogun_yae_miko_and_kujou_sara_genshin_impact_drawn_by_nonons", "raiden_shogun yae_miko genshin_impact nonons")]
	[InlineData("kujou_sara_genshin_impact_drawn_by_nonons", "genshin_impact kujou_sara nonons")]
	[InlineData("raiden_ei_genshin_impact_drawn_by_a_and_b", "raiden_shogun genshin_impact a b")]
	[InlineData("lucy_cyberpunk_drawn_by_no_1_artist", "lucy_(cyberpunk) cyberpunk no.1_artist")]
	[InlineData("yae_miko_and_4_more_genshin_impact_and_1_more_drawn_by_nonons", "yae_miko genshin_impact nonons")]
	[InlineData("someone_some_series_drawn_by_nonons", "nonons")]
	[InlineData("drawn_by_nonons", "nonons")]
	public void A_name_gives_its_artists_and_the_characters_and_series_the_library_can_tell_apart(string text, string expected)
	{
		Assert.Equal(expected.Split(' '), Reader.Read($"__{text}__{Md5}.jpg").Select(tag => tag.Name));
		Assert.Equal(expected.Split(' '), Reader.Read($"__{text}__sample-{Md5} (1).jpg").Select(tag => tag.Name));
	}

	[Theory]
	[InlineData("9D8D3F50F4221AC1F0C1C8A09922A4D7.png", Md5)]
	[InlineData("__a__sample-9d8d3f50f4221ac1f0c1c8a09922a4d7.jpg", Md5)]
	[InlineData("9d8d3f50f4221ac1f0c1c8a09922a4d79d8d3f50f4221ac1f0c1c8a09922a4d7.png", null)]
	[InlineData("G1oMNpZXYAAxwK_.jpg", null)]
	public void An_md5_is_found_in_a_name_only_when_its_whole(string fileName, string? md5) =>
		Assert.Equal(md5, DanbooruFileName.Md5In(fileName));
}
