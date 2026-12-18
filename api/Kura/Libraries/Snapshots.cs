using System.Text.RegularExpressions;
using Kura.Data;
using Kura.Models;
using Microsoft.EntityFrameworkCore;

namespace Kura.Libraries;

public sealed partial class Snapshots(string folder, string databasePath, ILogger<Snapshots> logger)
{
	public const int DailyKept = 14;
	public const int BeforeMigrationKept = 3;

	private const string Partial = ".partial";

	private readonly SemaphoreSlim _making = new(1, 1);

	public string Folder { get; } = folder;

	public static string DailyName(DateOnly day) => $"library-{day:yyyy-MM-dd}.db";

	public static string BeforeMigrationName(string migration) => $"library-before-{migration}.db";

	public bool HasDaily(DateOnly day) => File.Exists(Path.Combine(Folder, DailyName(day)));

	public Task MakeDailyAsync(DateOnly day, CancellationToken cancellation) =>
		MakeAsync(DailyName(day), SnapshotKind.Daily, DailyKept, cancellation);

	public Task MakeBeforeMigrationAsync(string migration, CancellationToken cancellation) =>
		MakeAsync(BeforeMigrationName(migration), SnapshotKind.BeforeMigration, BeforeMigrationKept, cancellation);

	public IReadOnlyList<SnapshotResponse> List()
	{
		if (!Directory.Exists(Folder))
		{
			return [];
		}

		return [.. new DirectoryInfo(Folder).EnumerateFiles("*.db")
			.Select(file => KindOf(file.Name) is { } kind ? new SnapshotResponse(file.Name, kind, file.LastWriteTimeUtc, file.Length) : null)
			.OfType<SnapshotResponse>()
			.OrderByDescending(snapshot => snapshot.MadeAt)
			.ThenByDescending(snapshot => snapshot.FileName, StringComparer.Ordinal)];
	}

	private static SnapshotKind? KindOf(string fileName) =>
		DailyFile().IsMatch(fileName) ? SnapshotKind.Daily
		: BeforeMigrationFile().IsMatch(fileName) ? SnapshotKind.BeforeMigration
		: null;

	private async Task MakeAsync(string name, SnapshotKind kind, int kept, CancellationToken cancellation)
	{
		await _making.WaitAsync(cancellation);
		try
		{
			Directory.CreateDirectory(Folder);
			foreach (string leftover in Directory.EnumerateFiles(Folder, $"*{Partial}"))
			{
				File.Delete(leftover);
			}

			string path = Path.Combine(Folder, name);
			string partial = path + Partial;
			await using (var db = LibraryDb.Open(databasePath))
			{
				await db.Database.ExecuteSqlAsync($"VACUUM INTO {partial}", cancellation);
			}

			File.Move(partial, path, overwrite: true);
			Prune(kind, kept);
		}
		finally
		{
			_making.Release();
		}
	}

	private void Prune(SnapshotKind kind, int kept)
	{
		var old = Directory.EnumerateFiles(Folder, "*.db")
			.Where(path => KindOf(Path.GetFileName(path)) == kind)
			.OrderByDescending(path => Path.GetFileName(path), StringComparer.Ordinal)
			.Skip(kept);
		foreach (string path in old)
		{
			try
			{
				File.Delete(path);
			}
			catch (Exception e) when (e is IOException or UnauthorizedAccessException)
			{
				logger.LogWarning(e, "Couldn't delete the old snapshot {Path}", path);
			}
		}
	}

	[GeneratedRegex(@"^library-\d{4}-\d{2}-\d{2}\.db$")]
	private static partial Regex DailyFile();

	[GeneratedRegex(@"^library-before-.+\.db$")]
	private static partial Regex BeforeMigrationFile();
}
