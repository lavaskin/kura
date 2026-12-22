using System.Text.RegularExpressions;
using Kura.Indexing;

namespace Kura.Tests;

public sealed partial class AddableFilesTests
{
	private static readonly string Site = File.ReadAllText(Repo.PathOf("src/app/shared/addable-files.ts"));

	[Fact]
	public void The_site_offers_to_add_the_types_the_indexer_reads()
	{
		var listed = ExtensionsList().Match(Site);

		Assert.True(listed.Success, "addable-files.ts has no ADDABLE_EXTENSIONS list");
		Assert.Equal(
			IndexableFiles.Extensions.Order(StringComparer.Ordinal),
			Quoted().Matches(listed.Groups[1].Value).Select(m => m.Groups[1].Value).Order(StringComparer.Ordinal));
	}

	[Fact]
	public void The_site_says_what_kura_reads_in_the_apis_words()
	{
		var said = Described().Match(Site);

		Assert.True(said.Success, "addable-files.ts has no WHAT_KURA_READS");
		Assert.Equal(IndexableFiles.Described, said.Groups[1].Value);
	}

	[GeneratedRegex(@"ADDABLE_EXTENSIONS\s*=\s*\[([^\]]*)\]")]
	private static partial Regex ExtensionsList();

	[GeneratedRegex(@"WHAT_KURA_READS\s*=\s*'([^']*)'")]
	private static partial Regex Described();

	[GeneratedRegex("'([^']*)'")]
	private static partial Regex Quoted();
}
