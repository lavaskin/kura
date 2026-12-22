using Kura.Data;
using Kura.Libraries;
using Kura.Tags;
using Microsoft.EntityFrameworkCore;

namespace Kura.Adding;

public static class AddedFiles
{
	public static async Task<bool> GiveAsync(LibraryDb db, TimeProvider time, Image image, string sha256, CancellationToken cancellation)
	{
		var added = await db.AddedFiles
			.Include(f => f.Addition)
			.ThenInclude(a => a!.Tags)
			.SingleOrDefaultAsync(f => f.Sha256 == sha256, cancellation);
		if (added?.Addition is not { } addition)
		{
			return false;
		}

		image.Archived |= addition.Archive;
		db.AddedFiles.Remove(added);
		await db.SaveChangesAsync(cancellation);
		if (addition.Tags.Count > 0)
		{
			await new LibraryTags(db, time).GiveAsync(
				new Dictionary<int, IReadOnlySet<int>> { [image.ImageId] = addition.Tags.Select(t => t.TagId).ToHashSet() },
				TagSource.Hand,
				cancellation);
		}

		if (addition.MakeSet)
		{
			await JoinSetAsync(db, addition, image, cancellation);
		}

		return true;
	}

	private static async Task JoinSetAsync(LibraryDb db, Addition addition, Image image, CancellationToken cancellation)
	{
		if (image.ImageSetId is not null)
		{
			return;
		}

		if (addition.ImageSetId is { } setId)
		{
			var members = await db.Images
				.Where(i => i.ImageSetId == setId)
				.InSetOrder()
				.ToListAsync(cancellation);
			if (members.Count > 0)
			{
				var fileNames = await SetService.FileNamesAsync(db, [.. members.Select(m => m.ImageId), image.ImageId], cancellation);
				int index = members.FindIndex(m => SetService.CompareByFileName(fileNames, image, m) < 0);
				members.Insert(index < 0 ? members.Count : index, image);
				image.ImageSetId = setId;
				for (int i = 0; i < members.Count; i++)
				{
					members[i].SetPosition = i;
				}

				await db.SaveChangesAsync(cancellation);
				return;
			}

			addition.ImageSetId = null;
		}

		if (addition.FirstImageId is { } firstId && firstId != image.ImageId)
		{
			var first = await db.Images
				.Where(i => i.ImageId == firstId && i.ImageSetId == null && i.Files.Any(f => !f.Missing))
				.SingleOrDefaultAsync(cancellation);
			if (first is not null)
			{
				var created = db.ImageSets.Add(new ImageSet()).Entity;
				await db.SaveChangesAsync(cancellation);
				var fileNames = await SetService.FileNamesAsync(db, [first.ImageId, image.ImageId], cancellation);
				Image[] ordered = SetService.CompareByFileName(fileNames, first, image) <= 0 ? [first, image] : [image, first];
				for (int i = 0; i < ordered.Length; i++)
				{
					ordered[i].ImageSetId = created.ImageSetId;
					ordered[i].SetPosition = i;
				}

				addition.ImageSetId = created.ImageSetId;
				addition.FirstImageId = null;
				await db.SaveChangesAsync(cancellation);
				return;
			}
		}

		addition.FirstImageId = image.ImageId;
		await db.SaveChangesAsync(cancellation);
	}

	public static async Task<int> WaitingAsync(LibraryDb db, Library library, int additionId, CancellationToken cancellation)
	{
		var paths = await db.AddedFiles
			.Where(f => f.AdditionId == additionId && !db.Files.Any(read => read.Path == f.Path))
			.Select(f => f.Path)
			.ToListAsync(cancellation);
		return paths.Count(path => File.Exists(library.PathOf(path)));
	}

	public static Task ForgetAsync(LibraryDb db, string path, CancellationToken cancellation) =>
		db.AddedFiles.Where(f => f.Path == path).ExecuteDeleteAsync(cancellation);
}
