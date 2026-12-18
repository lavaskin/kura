using System.Text.RegularExpressions;
using Kura.Data;
using Kura.Models;
using Microsoft.EntityFrameworkCore;

namespace Kura.Libraries;

public sealed partial class Snapshots(string folder, string databasePath, TimeProvider time, ILogger<Snapshots> logger) : IAsyncDisposable
{
	public const int DailyKept = 14;
	public const int BeforeMigrationKept = 3;

	private const string Partial = ".partial";

	private readonly SemaphoreSlim _making = new(1, 1);
	private readonly CancellationTokenSource _closing = new();
	private readonly Lock _dailyLock = new();
	private DateOnly? _triedDay;
	private Task _daily = Task.CompletedTask;

	public string Folder { get; } = folder;

	public static string BeforeMigrationName(string migration) => $"library-before-{migration}.db";

	public Task MakeDailyIfDueAsync()
	{
		var today = DateOnly.FromDateTime(time.GetLocalNow().DateTime);
		lock (_dailyLock)
		{
			if (_triedDay != today && _daily.IsCompleted && !_closing.IsCancellationRequested)
			{
				_triedDay = today;
				_daily = Task.Run(() => MakeDailyAsync(today));
			}

			return _daily;
		}
	}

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

	public async ValueTask DisposeAsync()
	{
		await _closing.CancelAsync();
		Task daily;
		lock (_dailyLock)
		{
			daily = _daily;
		}

		await daily;
	}

	private static string DailyName(DateOnly day) => $"library-{day:yyyy-MM-dd}.db";

	private static SnapshotKind? KindOf(string fileName) =>
		DailyFile().IsMatch(fileName) ? SnapshotKind.Daily
		: BeforeMigrationFile().IsMatch(fileName) ? SnapshotKind.BeforeMigration
		: null;

	private async Task MakeDailyAsync(DateOnly day)
	{
		try
		{
			if (!File.Exists(Path.Combine(Folder, DailyName(day))))
			{
				await MakeAsync(DailyName(day), SnapshotKind.Daily, DailyKept, _closing.Token);
			}
		}
		catch (OperationCanceledException) when (_closing.IsCancellationRequested)
		{
		}
		catch (Exception e)
		{
			logger.LogError(e, "Couldn't make the daily snapshot in {Folder}", Folder);
		}
	}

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
