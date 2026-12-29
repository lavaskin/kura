using Kura.Data;
using Kura.Http;
using Kura.Libraries;
using Kura.Models;
using Microsoft.EntityFrameworkCore;

namespace Kura.Tags;

public sealed class PresetService(LibraryService libraries, TimeProvider time)
{
	private const int FirstKey = 1;
	private const int LastKey = 9;

	public async Task<IReadOnlyList<PresetResponse>> ListAsync(string libraryId, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		return await ListAsync(db, cancellation);
	}

	public async Task<IReadOnlyList<PresetResponse>> SetAsync(string libraryId, int key, SetPresetRequest request, CancellationToken cancellation)
	{
		const string Refusal = "Couldn't set the preset";
		RefuseUnlessKey(key, Refusal);
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var (tag, _) = await new LibraryTags(db, time).FindOrCreateAsync(request.Name, Refusal, cancellation);
		await db.TriagePresets.Where(p => p.TagId == tag.TagId || p.Key == key).ExecuteDeleteAsync(cancellation);
		db.TriagePresets.Add(new TriagePreset { Key = key, TagId = tag.TagId });
		await db.SaveChangesAsync(cancellation);
		await transaction.CommitAsync(cancellation);
		return await ListAsync(db, cancellation);
	}

	public async Task<IReadOnlyList<PresetResponse>> RemoveAsync(string libraryId, int key, CancellationToken cancellation)
	{
		RefuseUnlessKey(key, "Couldn't remove the preset");
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		await db.TriagePresets.Where(p => p.Key == key).ExecuteDeleteAsync(cancellation);
		return await ListAsync(db, cancellation);
	}

	private async Task<IReadOnlyList<PresetResponse>> ListAsync(LibraryDb db, CancellationToken cancellation)
	{
		var keys = await db.TriagePresets.ToDictionaryAsync(p => p.TagId, p => p.Key, cancellation);
		var ids = keys.Keys.ToList();
		var tags = await new LibraryTags(db, time).Responses(db.Tags.Where(t => ids.Contains(t.TagId))).ToListAsync(cancellation);
		return [.. tags.Select(t => new PresetResponse(keys[t.Id], t)).OrderBy(p => p.Key)];
	}

	private static void RefuseUnlessKey(int key, string refusal)
	{
		if (key is < FirstKey or > LastKey)
		{
			throw RefusedException.BadRequest($"{refusal}: presets go on the keys {FirstKey} to {LastKey}.");
		}
	}
}
