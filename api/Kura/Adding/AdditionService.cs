using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using Kura.Data;
using Kura.Desktop;
using Kura.Folders;
using Kura.Http;
using Kura.Indexing;
using Kura.Libraries;
using Kura.Models;
using Kura.Tags;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace Kura.Adding;

public sealed class AdditionService(LibraryService libraries, TimeProvider time, ILogger<AdditionService> logger)
{
	private const int BufferSize = 1 << 20;
	private const string BatchName = "yyyy-MM-dd HH.mm";
	private const string SentAs = "application/octet-stream";

	public async Task<AdditionResponse> StartAsync(string libraryId, StartAdditionRequest request, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		var started = time.GetLocalNow();
		return await library.OneMoveAtATimeAsync(() => StartAsync(library, request, started, cancellation), cancellation);
	}

	private async Task<AdditionResponse> StartAsync(Library library, StartAdditionRequest request, DateTimeOffset started, CancellationToken cancellation)
	{
		const string Refusal = "Couldn't add the files";
		await using var db = library.OpenDb();
		var imported = await ImportedFolders.ReadAsync(db, cancellation);
		string inbox = InboxFolder.Choose(FolderScan.Folders(library.Root).Keys, imported);

		await using var transaction = await db.Database.BeginTransactionAsync(cancellation);
		var tags = new LibraryTags(db, time);
		var chosen = new HashSet<int>();
		foreach (string name in request.Tags ?? [])
		{
			chosen.Add((await tags.FindOrCreateAsync(name, Refusal, cancellation)).TagId);
		}

		string folder = inbox == LibraryFolders.Root ? inbox : await BatchFolderAsync(library, db, inbox, started, cancellation);
		var addition = db.Additions.Add(new Addition { Folder = folder, Archive = request.Archive, MakeSet = request.MakeSet, DateStarted = started.UtcDateTime }).Entity;
		addition.Tags.AddRange(chosen.Select(tagId => new AdditionTag { TagId = tagId }));
		await db.SaveChangesAsync(cancellation);
		await transaction.CommitAsync(cancellation);
		logger.LogInformation("Started adding files to {Folder} in the library at {Root}", folder, library.Root);
		return new AdditionResponse(addition.AdditionId, folder, 0);
	}

	public async Task<AdditionResponse> GetAsync(string libraryId, int additionId, CancellationToken cancellation)
	{
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		await using var db = library.OpenDb();
		string folder = await db.Additions.Where(a => a.AdditionId == additionId).Select(a => a.Folder).SingleOrDefaultAsync(cancellation)
			?? throw RefusedException.NotFound("Couldn't find that batch of files in this library.");
		return new AdditionResponse(additionId, folder, await AddedFiles.WaitingAsync(db, library, additionId, cancellation));
	}

	public async Task<AddedFileResponse> AddFileAsync(
		string libraryId,
		int additionId,
		AddFileRequest request,
		string? contentType,
		Stream body,
		CancellationToken cancellation)
	{
		string refusal = $"Couldn't add {request.Name}";
		if (!MediaTypeHeaderValue.TryParse(contentType, out var sent) || !sent.MediaType.Equals(SentAs, StringComparison.OrdinalIgnoreCase))
		{
			throw new RefusedException(StatusCodes.Status415UnsupportedMediaType, $"{refusal}: kura only takes a file sent as {SentAs}.");
		}

		string name = NameOf(request.Name);
		if (IndexableFiles.KindOf(name) is null)
		{
			throw new RefusedException(StatusCodes.Status415UnsupportedMediaType, $"{refusal}: {IndexableFiles.Described}");
		}

		var modified = ModifiedOf(request.Modified);
		string? source = ImageSource.Read(request.Source);
		var library = await libraries.FindOpenAsync(libraryId, cancellation);
		string folder;
		await using (var db = library.OpenDb())
		{
			folder = await db.Additions.Where(a => a.AdditionId == additionId).Select(a => a.Folder).SingleOrDefaultAsync(cancellation)
				?? throw RefusedException.NotFound($"{refusal}: kura has no batch of files with that id in this library.");
		}

		string temporary = Path.Combine(library.AddingFolder, $"{Guid.NewGuid():N}.part");
		try
		{
			string sha256 = await ReceiveAsync(library, body, temporary, modified, refusal, cancellation);
			return await library.OneMoveAtATimeAsync(
				() => PlaceAsync(library, additionId, folder, name, source, temporary, sha256, refusal, cancellation),
				cancellation);
		}
		finally
		{
			Discard(temporary);
		}
	}

	private static string NameOf(string? name)
	{
		if (string.IsNullOrEmpty(name) || name is "." or ".." || name.Contains('/') || name.Contains('\0'))
		{
			throw RefusedException.BadRequest($"Couldn't add the file: {(string.IsNullOrEmpty(name) ? "it has no name" : $"{name} isn't a file's name")}.");
		}

		return IndexableFiles.IsHidden(name) ? $"_{name}" : name;
	}

	private static DateTime? ModifiedOf(long? milliseconds)
	{
		if (milliseconds is not { } since)
		{
			return null;
		}

		try
		{
			return DateTimeOffset.FromUnixTimeMilliseconds(since).UtcDateTime;
		}
		catch (ArgumentOutOfRangeException)
		{
			throw RefusedException.Unreadable("modified");
		}
	}

	private static async Task<string> BatchFolderAsync(Library library, LibraryDb db, string inbox, DateTimeOffset started, CancellationToken cancellation)
	{
		string name = started.ToString(BatchName, CultureInfo.InvariantCulture);
		for (int copy = 0; ; copy++)
		{
			string folder = $"{inbox}/{(copy == 0 ? name : $"{name} ({copy})")}";
			string full = library.PathOf(folder);
			if (!Directory.Exists(full) && !File.Exists(full) && !await db.Additions.AnyAsync(a => a.Folder == folder, cancellation))
			{
				return folder;
			}
		}
	}

	private static async Task<string> ReceiveAsync(Library library, Stream body, string temporary, DateTime? modified, string refusal, CancellationToken cancellation)
	{
		using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
		try
		{
			await using var file = Writing(() => OpenTemporary(library, temporary), refusal);
			int read;
			while ((read = await body.ReadAsync(buffer.AsMemory(0, BufferSize), cancellation)) > 0)
			{
				sha256.AppendData(buffer, 0, read);
				await WritingAsync(file.WriteAsync(buffer.AsMemory(0, read), cancellation).AsTask(), refusal);
			}

			Writing(() => file.Flush(flushToDisk: true), refusal);
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(buffer);
		}

		if (modified is { } at)
		{
			Writing(() => File.SetLastWriteTimeUtc(temporary, at), refusal);
		}

		return Convert.ToHexStringLower(sha256.GetHashAndReset());
	}

	private static FileStream OpenTemporary(Library library, string temporary)
	{
		Directory.CreateDirectory(library.AddingFolder);
		return new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 0, FileOptions.Asynchronous);
	}

	private async Task<AddedFileResponse> PlaceAsync(
		Library library,
		int additionId,
		string folder,
		string name,
		string? source,
		string temporary,
		string sha256,
		string refusal,
		CancellationToken cancellation)
	{
		await using var db = library.OpenDb();
		var known = await db.Images
			.Where(i => i.Sha256 == sha256)
			.Select(i => new { i.ImageId, Paths = i.Files.Where(f => !f.Missing).OrderBy(f => f.FileId).Select(f => f.Path).ToList() })
			.SingleOrDefaultAsync(cancellation);
		if (known?.Paths.FirstOrDefault(path => library.FileOnDisk(path) is not null) is { } kept)
		{
			if (source is not null)
			{
				await db.Images
					.Where(i => i.ImageId == known.ImageId && i.Source == null)
					.ExecuteUpdateAsync(set => set.SetProperty(i => i.Source, source), cancellation);
			}

			return new AddedFileResponse(AddedOutcome.Already, kept, known.ImageId);
		}

		if (await db.AddedFiles.SingleOrDefaultAsync(f => f.Sha256 == sha256, cancellation) is { } waiting)
		{
			if (File.Exists(library.PathOf(waiting.Path)))
			{
				waiting.Source ??= source;
				await db.SaveChangesAsync(cancellation);
				return new AddedFileResponse(AddedOutcome.Waiting, waiting.Path, null);
			}

			db.AddedFiles.Remove(waiting);
			await db.SaveChangesAsync(cancellation);
		}

		bool deletedBefore = known is null && await db.DeletedImages.AnyAsync(d => d.Sha256 == sha256, cancellation);
		Writing(() => FolderChain.Make(library, folder), refusal);
		string path = await MoveInAsync(library, db, additionId, sha256, folder, name, source, temporary, refusal, cancellation);
		logger.LogInformation("Added {Path} to the library at {Root}", path, library.Root);
		return new AddedFileResponse(deletedBefore ? AddedOutcome.DeletedBefore : AddedOutcome.Added, path, null);
	}

	private static async Task<string> MoveInAsync(
		Library library,
		LibraryDb db,
		int additionId,
		string sha256,
		string folder,
		string name,
		string? source,
		string temporary,
		string refusal,
		CancellationToken cancellation)
	{
		for (int copy = 0; ; copy++)
		{
			string path = LibraryFolders.PathOf(folder, name, copy);
			if (await db.Files.AnyAsync(f => f.Path == path, cancellation) || await db.AddedFiles.AnyAsync(f => f.Path == path, cancellation))
			{
				continue;
			}

			var added = db.AddedFiles.Add(new AddedFile { Sha256 = sha256, AdditionId = additionId, Path = path, Source = source }).Entity;
			await db.SaveChangesAsync(cancellation);
			try
			{
				Renames.WithoutReplacing(temporary, library.PathOf(path));
				return path;
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				db.AddedFiles.Remove(added);
				await db.SaveChangesAsync(CancellationToken.None);
				if (e is not FileTakenException)
				{
					throw Refused(refusal, e);
				}
			}
		}
	}

	private static T Writing<T>(Func<T> work, string refusal)
	{
		try
		{
			return work();
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			throw Refused(refusal, e);
		}
	}

	private static void Writing(Action work, string refusal)
	{
		try
		{
			work();
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			throw Refused(refusal, e);
		}
	}

	private static async Task WritingAsync(Task work, string refusal)
	{
		try
		{
			await work;
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			throw Refused(refusal, e);
		}
	}

	private static RefusedException Refused(string refusal, Exception problem) => RefusedException.Conflict($"{refusal}: {problem switch
	{
		UnauthorizedAccessException => "kura isn't allowed to write it into the library.",
		PathTooLongException => "its name, or its folder's, would be too long.",
		InTheWayException => "there's a file or a link where its folder would be.",
		CrossDeviceException => "kura's own folder in the library is on another disk.",
		IOException { HResult: Renames.Errno.NoSpace } => "the disk is full.",
		IOException { HResult: Renames.Errno.ReadOnly } => "the disk is read-only.",
		_ => "something went wrong in kura while writing it.",
	}}");

	private void Discard(string temporary)
	{
		try
		{
			File.Delete(temporary);
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			logger.LogWarning(e, "Couldn't delete {Path}, a file left half-added", temporary);
		}
	}
}
