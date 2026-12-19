using System.Net;
using System.Net.Http.Json;
using Kura.Data;
using Kura.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Kura.Tests.Integration;

public sealed class CategoryTests : LibraryFolderTest
{
	[Fact]
	public async Task A_library_starts_with_danboorus_five_and_its_categories_can_be_added_renamed_recoloured_reordered_and_made_the_default()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		int image = (await kura.Images(library.Id)).Single().Id;

		Assert.Equal(
			[
				("artist", CategoryColour.Orange, "art", false),
				("series", CategoryColour.Purple, "copy,copyright", false),
				("character", CategoryColour.Green, "char", false),
				("general", CategoryColour.Blue, "gen", true),
				("meta", CategoryColour.Yellow, "", false),
			],
			(await kura.Categories(library.Id)).Select(c => (c.Name, c.Colour, string.Join(",", c.Prefixes), c.Default)));

		var added = await Succeeded(await Add(kura, library.Id, " Body Style ", CategoryColour.Teal));
		var bodyStyle = added[^1];
		Assert.Equal(("body_style", CategoryColour.Teal, 0), (bodyStyle.Name, bodyStyle.Colour, bodyStyle.TagCount));
		await Succeeded(await AddPrefix(kura, library.Id, bodyStyle.Id, "Body"));
		await kura.Tag(library.Id, image, "body:hatchback");
		await kura.Tag(library.Id, image, "body style:coupe");
		await kura.Tag(library.Id, image, "artist:minah");
		Assert.Equal(
			[("minah", "artist"), ("coupe", "body_style"), ("hatchback", "body_style")],
			await TagsOf(kura, library.Id, image));

		var changed = await Succeeded(await Change(kura, library.Id, bodyStyle.Id, new ChangeCategoryRequest("shape", CategoryColour.Pink, 0, true)));

		Assert.Equal(["shape", "artist", "series", "character", "general", "meta"], changed.Select(c => c.Name));
		Assert.Equal((CategoryColour.Pink, true, 2, "body"), (changed[0].Colour, changed[0].Default, changed[0].TagCount, string.Join(",", changed[0].Prefixes)));
		Assert.False(changed.Single(c => c.Name == "general").Default);
		Assert.Equal(
			[("coupe", "shape"), ("hatchback", "shape"), ("minah", "artist")],
			await TagsOf(kura, library.Id, image));
		await kura.Tag(library.Id, image, "sedan");
		await kura.Tag(library.Id, image, "body_style:estate");
		Assert.Equal("shape", await CategoryOf(kura, library.Id, "sedan"));
		Assert.Equal("shape", await CategoryOf(kura, library.Id, "body_style:estate"));

		var moved = await Succeeded(await Change(kura, library.Id, bodyStyle.Id, new ChangeCategoryRequest(null, null, 99, null)));
		Assert.Equal(["artist", "series", "character", "general", "meta", "shape"], moved.Select(c => c.Name));

		var renamedOntoPrefix = await Succeeded(await Change(kura, library.Id, bodyStyle.Id, new ChangeCategoryRequest("Body", null, null, null)));
		Assert.Equal("body", renamedOntoPrefix[^1].Name);
		Assert.Empty(renamedOntoPrefix[^1].Prefixes);
		Assert.Equal(
			"Couldn't change body: make another category the default instead.",
			await KuraApp.Refused(await Change(kura, library.Id, bodyStyle.Id, new ChangeCategoryRequest(null, null, null, false)), HttpStatusCode.BadRequest));
		Assert.Equal(
			"Couldn't find that category.",
			await KuraApp.Refused(await Change(kura, library.Id, 99, new ChangeCategoryRequest("nothing", null, null, null)), HttpStatusCode.NotFound));
	}

	[Fact]
	public async Task A_name_or_prefix_is_refused_when_another_category_has_it_or_a_tag_or_alias_starts_with_it()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		int image = (await kura.Images(library.Id)).Single().Id;
		var categories = await kura.CategoryIds(library.Id);
		await kura.Tag(library.Id, image, "re:zero");
		int subaru = (await kura.Tag(library.Id, image, "natsuki_subaru")).TagId;
		await kura.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/tags/{subaru}/aliases", new AddAliasRequest("rz:subaru"), KuraApp.Json);

		Assert.Equal(
			"Couldn't add the category: there's already a category called character.",
			await KuraApp.Refused(await Add(kura, library.Id, "Character", CategoryColour.Lime), HttpStatusCode.Conflict));
		Assert.Equal(
			"Couldn't add the category: copy is already a prefix of series.",
			await KuraApp.Refused(await Add(kura, library.Id, "copy", CategoryColour.Lime), HttpStatusCode.Conflict));
		Assert.Equal(
			"Couldn't add the prefix: there's already a category called series.",
			await KuraApp.Refused(await AddPrefix(kura, library.Id, categories["general"], "series"), HttpStatusCode.Conflict));
		Assert.Equal(
			"Couldn't add the prefix: char is already a prefix of character.",
			await KuraApp.Refused(await AddPrefix(kura, library.Id, categories["general"], "char"), HttpStatusCode.Conflict));
		Assert.Equal(
			"Couldn't add the prefix: the tag re:zero starts with re:, so typing it would mean zero in that category.",
			await KuraApp.Refused(await AddPrefix(kura, library.Id, categories["series"], "re"), HttpStatusCode.Conflict));
		Assert.Equal(
			"Couldn't rename meta: rz:subaru, an alias of natsuki_subaru, starts with rz:, so typing it would mean subaru in that category.",
			await KuraApp.Refused(await Change(kura, library.Id, categories["meta"], new ChangeCategoryRequest("rz", null, null, null)), HttpStatusCode.Conflict));
		Assert.Contains(
			"can't have a :",
			await KuraApp.Refused(await Add(kura, library.Id, "make:model", CategoryColour.Lime), HttpStatusCode.BadRequest));
		Assert.Equal(
			"Couldn't add the prefix: series is the category's own name, which is always one of its prefixes.",
			await KuraApp.Refused(await AddPrefix(kura, library.Id, categories["series"], "series"), HttpStatusCode.BadRequest));

		await Succeeded(await Change(kura, library.Id, categories["series"], new ChangeCategoryRequest("franchise", null, null, null)));
		await kura.Tag(library.Id, image, "series:blue_archive");

		await kura.Tag(library.Id, image, "franchise:blue_lock");

		Assert.Equal("general", await CategoryOf(kura, library.Id, "series:blue_archive"));
		Assert.Equal("franchise", await CategoryOf(kura, library.Id, "blue_lock"));
		Assert.Contains(
			"the tag series:blue_archive starts with series:",
			await KuraApp.Refused(await AddPrefix(kura, library.Id, categories["series"], "series"), HttpStatusCode.Conflict));
		var removed = await Succeeded(await kura.Client.DeleteAsync($"/api/libraries/{library.Id}/categories/{categories["series"]}/prefixes?name=Copy"));
		Assert.Equal(["copyright"], removed.Single(c => c.Name == "franchise").Prefixes);
		await kura.Tag(library.Id, image, "copy:fate");
		Assert.Equal("general", await CategoryOf(kura, library.Id, "copy:fate"));
	}

	[Fact]
	public async Task Deleting_a_category_moves_its_tags_to_the_one_chosen_and_the_default_and_the_last_cant_be_deleted()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, 1);
		int image = (await kura.Images(library.Id)).Single().Id;
		var categories = await kura.CategoryIds(library.Id);
		await kura.Tag(library.Id, image, "meta:highres");
		await kura.Tag(library.Id, image, "artist:minah");
		await kura.Tag(library.Id, image, "character:hu_tao");

		Assert.Equal(
			"Couldn't delete general: it's the default category. Make another category the default first.",
			await KuraApp.Refused(await Delete(kura, library.Id, categories["general"]), HttpStatusCode.Conflict));
		Assert.Equal(
			"Couldn't delete meta: choose another category for its tags.",
			await KuraApp.Refused(await Delete(kura, library.Id, categories["meta"], categories["meta"]), HttpStatusCode.BadRequest));

		var withoutMeta = await Succeeded(await Delete(kura, library.Id, categories["meta"], categories["artist"]));
		var withoutCharacter = await Succeeded(await Delete(kura, library.Id, categories["character"]));

		Assert.Equal(["artist", "series", "character", "general"], withoutMeta.Select(c => c.Name));
		Assert.Equal(["artist", "series", "general"], withoutCharacter.Select(c => c.Name));
		Assert.Equal([2, 0, 1], withoutCharacter.Select(c => c.TagCount));
		Assert.Equal(
			[("highres", "artist"), ("minah", "artist"), ("hu_tao", "general")],
			await TagsOf(kura, library.Id, image));
		await kura.Tag(library.Id, image, "meta:absurdres");
		Assert.Equal("general", await CategoryOf(kura, library.Id, "meta:absurdres"));

		await Succeeded(await Delete(kura, library.Id, categories["series"]));
		await Succeeded(await Change(kura, library.Id, categories["artist"], new ChangeCategoryRequest(null, null, null, true)));
		await Succeeded(await Delete(kura, library.Id, categories["general"]));

		Assert.Equal(
			"Couldn't delete artist: it's the library's only category.",
			await KuraApp.Refused(await Delete(kura, library.Id, categories["artist"]), HttpStatusCode.Conflict));
		Assert.Equal([("artist", 4)], (await kura.Categories(library.Id)).Select(c => (c.Name, c.TagCount)));
	}

	[Fact]
	public async Task A_library_from_before_categories_gets_danboorus_five_with_every_tag_kept_in_its_category()
	{
		TestMedia.Image(LibraryFolder, "a.png", 1);
		var first = Start();
		var library = await first.AddLibrary(LibraryFolder);
		await first.Indexed(library.Id, 1);
		int image = (await first.Images(library.Id)).Single().Id;
		foreach (string tag in new[] { "minah", "genshin_impact", "hu_tao", "long_hair", "highres" })
		{
			await first.Tag(library.Id, image, tag);
		}

		int huTao = (await first.FindTag(library.Id, "hu_tao")).Id;
		await first.Imply(library.Id, huTao, "genshin_impact");
		await first.Client.PostAsJsonAsync($"/api/libraries/{library.Id}/tags/{huTao}/aliases", new AddAliasRequest("hutao"), KuraApp.Json);
		await StopAsync(first);
		RollBackToTags(
			"""
			UPDATE tag SET Category = CASE Name
				WHEN 'minah' THEN 1
				WHEN 'genshin_impact' THEN 2
				WHEN 'hu_tao' THEN 3
				WHEN 'long_hair' THEN 4
				WHEN 'highres' THEN 5
			END;
			""");

		var second = Start();
		await second.Indexed(library.Id, 1);

		Assert.Equal(
			["artist", "series", "character", "general", "meta"],
			(await second.Categories(library.Id)).Select(c => c.Name));
		Assert.Equal(
			[("minah", "artist"), ("genshin_impact", "series"), ("hu_tao", "character"), ("long_hair", "general"), ("highres", "meta")],
			await TagsOf(second, library.Id, image));
		Assert.Equal(huTao, (await second.FindTag(library.Id, "hutao")).Id);
		Assert.Equal(["genshin_impact"], (await second.TagDetails(library.Id, huTao)).Parents.Select(t => t.Name));
	}

	private void RollBackToTags(string sql)
	{
		string database = Path.Combine(LibraryFolder, ".kura", "library.db");
		using (var db = LibraryDb.Open(database))
		{
			db.GetService<IMigrator>().Migrate(db.Database.GetMigrations().Single(m => m.EndsWith("_Tags", StringComparison.Ordinal)));
			db.Database.ExecuteSqlRaw(sql);
		}

		SqliteConnection.ClearPool(new SqliteConnection(LibraryDb.ConnectionString(database)));
	}

	private static Task<HttpResponseMessage> Add(KuraApp kura, string libraryId, string name, CategoryColour colour) =>
		kura.Client.PostAsJsonAsync($"/api/libraries/{libraryId}/categories", new AddCategoryRequest(name, colour), KuraApp.Json);

	private static Task<HttpResponseMessage> Change(KuraApp kura, string libraryId, int categoryId, ChangeCategoryRequest change) =>
		kura.Client.PatchAsJsonAsync($"/api/libraries/{libraryId}/categories/{categoryId}", change, KuraApp.Json);

	private static Task<HttpResponseMessage> AddPrefix(KuraApp kura, string libraryId, int categoryId, string prefix) =>
		kura.Client.PostAsJsonAsync($"/api/libraries/{libraryId}/categories/{categoryId}/prefixes", new AddPrefixRequest(prefix), KuraApp.Json);

	private static Task<HttpResponseMessage> Delete(KuraApp kura, string libraryId, int categoryId, int? moveTagsTo = null) =>
		kura.Client.DeleteAsync($"/api/libraries/{libraryId}/categories/{categoryId}{(moveTagsTo is { } to ? $"?moveTagsTo={to}" : "")}");

	private static Task<List<CategoryResponse>> Succeeded(HttpResponseMessage response) => KuraApp.Succeeded<List<CategoryResponse>>(response);

	private static async Task<string> CategoryOf(KuraApp kura, string libraryId, string tag)
	{
		var categories = (await kura.Categories(libraryId)).ToDictionary(c => c.Id, c => c.Name);
		return categories[(await kura.FindTag(libraryId, tag)).CategoryId];
	}

	private static async Task<List<(string, string)>> TagsOf(KuraApp kura, string libraryId, int image)
	{
		var categories = (await kura.Categories(libraryId)).ToDictionary(c => c.Id, c => c.Name);
		return [.. (await kura.Details(libraryId, image)).Tags.Select(t => (t.Name, categories[t.CategoryId]))];
	}
}
