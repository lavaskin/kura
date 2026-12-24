using System.Net;
using Kura.Data;
using Kura.Libraries;
using Kura.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Kura.Tests.Integration;

public sealed class SourceTests : LibraryFolderTest
{
	[Fact]
	public async Task A_lookup_saves_each_posts_link_as_the_source_of_an_image_with_none_and_one_cleared_stays_cleared()
	{
		await using var danbooru = await StandInDanbooru.StartAsync();
		var (kura, library, images) = await StartAsync(danbooru, "a.png", "b.png", "c.png", "d.png");
		string tooLong = $"https://example.com/{new string('a', ImageSource.Longest)}";
		danbooru.Post(1, images["a.png"].Md5, "g", source: " https://twitter.com/someone/status/1 ");
		danbooru.Post(2, images["b.png"].Md5, "g");
		danbooru.Post(3, images["c.png"].Md5, "g", source: "File provided by artist");
		danbooru.Post(4, images["d.png"].Md5, "g", source: tooLong);
		int a = images["a.png"].Id;
		int b = images["b.png"].Id;
		await kura.SetSource(library, b, "https://example.com/mine");

		await kura.LookUp(library);

		Assert.Equal("https://twitter.com/someone/status/1", await SourceOf(kura, library, a));
		Assert.Equal("https://example.com/mine", await SourceOf(kura, library, b));
		Assert.Null(await SourceOf(kura, library, images["c.png"].Id));
		Assert.Null(await SourceOf(kura, library, images["d.png"].Id));

		Assert.Equal("https://example.com/changed", await kura.SetSource(library, b, "https://example.com/changed"));
		Assert.Equal("https://example.com/changed", await SourceOf(kura, library, b));
		Assert.Contains("2,000", await KuraApp.Refused(await kura.PutSource(library, b, tooLong), HttpStatusCode.BadRequest));
		Assert.Equal("https://example.com/changed", await SourceOf(kura, library, b));

		await kura.DeleteImages(library, [a]);
		await kura.RestoreImages(library, [a]);
		Assert.Equal("https://twitter.com/someone/status/1", await SourceOf(kura, library, a));

		Assert.Null(await kura.SetSource(library, a, null));
		await kura.LookUp(library, new LastLookUpResponse(0, 0));
		Assert.Null(await SourceOf(kura, library, a));
	}

	[Theory]
	[InlineData("example.com/1")]
	[InlineData("javascript:alert(1)")]
	[InlineData("file:///home/someone/a.png")]
	[InlineData("https://")]
	public async Task A_source_that_isnt_a_web_address_is_refused_and_the_one_there_stays(string source)
	{
		await using var danbooru = await StandInDanbooru.StartAsync();
		var (kura, library, images) = await StartAsync(danbooru, "a.png");
		int a = images["a.png"].Id;
		await kura.SetSource(library, a, "https://example.com/1");

		Assert.Contains("web address", await KuraApp.Refused(await kura.PutSource(library, a, source), HttpStatusCode.BadRequest));

		Assert.Equal("https://example.com/1", await SourceOf(kura, library, a));
		await KuraApp.Refused(await kura.PutSource(library, 9999, "https://example.com/1"), HttpStatusCode.NotFound);
	}

	[Fact]
	public async Task Links_kept_with_lookups_before_images_had_sources_become_their_images_sources()
	{
		await using var danbooru = await StandInDanbooru.StartAsync();
		var (kura, library, images) = await StartAsync(danbooru, "a.png", "b.png");
		danbooru.Post(1, images["a.png"].Md5, "g");
		danbooru.Post(2, images["b.png"].Md5, "g");
		await kura.LookUp(library);
		await StopAsync(kura);
		string database = Path.Combine(LibraryFolder, Library.KuraFolderName, "library.db");
		using (var db = LibraryDb.Open(database))
		{
			var migrations = db.Database.GetMigrations().ToList();
			db.GetService<IMigrator>().Migrate(migrations[migrations.FindIndex(m => m.EndsWith("_ImageSources", StringComparison.Ordinal)) - 1]);
			db.Database.ExecuteSql($"UPDATE danbooru_lookup SET Source = 'File provided by artist' WHERE ImageId = {images["b.png"].Id}");
		}

		SqliteConnection.ClearPool(new SqliteConnection(LibraryDb.ConnectionString(database)));
		var again = Start(services: danbooru.Use);
		await again.Indexed(library, 2);

		Assert.Equal("https://example.com/1", await SourceOf(again, library, images["a.png"].Id));
		Assert.Null(await SourceOf(again, library, images["b.png"].Id));
		Assert.Equal(2, (await again.Details(library, images["b.png"].Id)).Suggestions.PostId);
	}

	private async Task<(KuraApp Kura, string Library, Dictionary<string, ImageResponse> Images)> StartAsync(StandInDanbooru danbooru, params string[] names)
	{
		for (int i = 0; i < names.Length; i++)
		{
			TestMedia.Image(LibraryFolder, names[i], i + 1);
		}

		var kura = Start(services: danbooru.Use);
		string library = (await kura.AddLibrary(LibraryFolder)).Id;
		await kura.Indexed(library, names.Length);
		return (kura, library, (await kura.Images(library)).ToDictionary(i => i.FileName));
	}

	private static async Task<string?> SourceOf(KuraApp kura, string library, int imageId) => (await kura.Details(library, imageId)).Source;
}
