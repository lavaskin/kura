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

		return true;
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
