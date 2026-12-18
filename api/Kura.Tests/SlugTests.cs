using Kura.Libraries;

namespace Kura.Tests;

public sealed class SlugTests
{
	[Theory]
	[InlineData("anime", "anime")]
	[InlineData("Blue Archive", "blue-archive")]
	[InlineData("  _tosort (2024)!", "tosort-2024")]
	[InlineData("ゼンレスゾーンゼロ", "ゼンレスゾーンゼロ")]
	[InlineData("!!!", "library")]
	public void A_name_becomes_lowercase_letters_and_digits_joined_by_dashes(string name, string slug) =>
		Assert.Equal(slug, Slug.From(name));

	[Fact]
	public void A_taken_slug_gets_the_next_free_number() =>
		Assert.Equal("anime-3", Slug.Unique("Anime", ["anime", "anime-2", "anime-4"]));
}
