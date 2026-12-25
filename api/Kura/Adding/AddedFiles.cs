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
		image.Source ??= added.Source;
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

		List<Image> members;
		int setId;
		if (addition.SetMade)
		{
			if (addition.ImageSetId is not { } made || !await db.Images.AnyAsync(i => i.ImageSetId == made && i.Files.Any(f => !f.Missing), cancellation))
			{
				return;
			}

			setId = made;
			members = await db.Images.Where(i => i.ImageSetId == setId).InSetOrder().ToListAsync(cancellation);
		}
		else
		{
			var first = addition.FirstImageId is { } firstId && firstId != image.ImageId
				? await db.Images.SingleOrDefaultAsync(i => i.ImageId == firstId && i.ImageSetId == null && i.Files.Any(f => !f.Missing), cancellation)
				: null;
			if (first is null)
			{
				addition.FirstImageId = image.ImageId;
				await db.SaveChangesAsync(cancellation);
				return;
			}

			setId = await SetMembers.NewSetAsync(db, cancellation);
			members = [first];
			addition.SetMade = true;
			addition.ImageSetId = setId;
			addition.FirstImageId = null;
		}

		var byName = await SetMembers.ByFileNameAsync(db, [.. members.Select(m => m.ImageId), image.ImageId], cancellation);
		int index = members.FindIndex(m => byName.Compare(image, m) < 0);
		members.Insert(index < 0 ? members.Count : index, image);
		SetMembers.Place(members, setId);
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
