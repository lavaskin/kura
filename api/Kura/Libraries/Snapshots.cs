using System.Text.RegularExpressions;
using Kura.Data;
using Kura.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static SQLitePCL.raw;

namespace Kura.Libraries;

public sealed partial class Snapshots(string folder, string databasePath, TimeProvider time, ILogger<Snapshots> logger) : IAsyncDisposable
{
	private const int DailyKept = 14;
	private const int BeforeMigrationKept = 3;
	private const string Partial = ".partial";

	private readonly SemaphoreSlim _making = new(1, 1);
	private readonly CancellationTokenSource _closing = new();
	private readonly Lock _dailyLock = new();
	private DateOnly? _triedDay;
	private Task _daily = Task.CompletedTask;
	private SnapshotFailureResponse? _dailyFailure;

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

	public SnapshotListResponse List()
	{
		SnapshotFailureResponse? failure;
		lock (_dailyLock)
		{
			failure = _dailyFailure;
		}

		return new SnapshotListResponse(Folder, DailyKept, BeforeMigrationKept, failure, Made());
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

	private List<SnapshotResponse> Made()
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

	private async Task MakeDailyAsync(DateOnly day)
	{
		SnapshotFailureResponse? failure = null;
		try
		{
			await MakeAsync(DailyName(day), SnapshotKind.Daily, DailyKept, _closing.Token);
		}
		catch (OperationCanceledException) when (_closing.IsCancellationRequested)
		{
			return;
		}
		catch (Exception e)
		{
			logger.LogError(e, "Couldn't make the daily snapshot in {Folder}", Folder);
			failure = new SnapshotFailureResponse(day, WhyNot(e));
		}

		lock (_dailyLock)
		{
			_dailyFailure = failure;
		}
	}

	private string WhyNot(Exception e) => e switch
	{
		SqliteException { SqliteErrorCode: SQLITE_FULL } => "the disk is full.",
		SqliteException { SqliteErrorCode: SQLITE_CANTOPEN or SQLITE_READONLY or SQLITE_PERM } or IOException or UnauthorizedAccessException =>
			$"kura can't write to {Folder}.",
		_ => e.Message,
	};

	private async Task MakeAsync(string name, SnapshotKind kind, int kept, CancellationToken cancellation)
	{
		await _making.WaitAsync(cancellation);
		try
		{
			string path = Path.Combine(Folder, name);
			if (File.Exists(path))
			{
				return;
			}

			Directory.CreateDirectory(Folder);
			foreach (string leftover in Directory.EnumerateFiles(Folder, $"*{Partial}"))
			{
				File.Delete(leftover);
			}

			string partial = path + Partial;
			try
			{
				await using (var db = LibraryDb.Open(databasePath))
				{
					await db.Database.ExecuteSqlAsync($"VACUUM INTO {partial}", cancellation);
				}

				File.Move(partial, path);
			}
			catch
			{
				TryDelete(partial);
				throw;
			}

			File.SetLastWriteTimeUtc(path, time.GetUtcNow().UtcDateTime);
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
			TryDelete(path);
		}
	}

	private void TryDelete(string path)
	{
		try
		{
			File.Delete(path);
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			logger.LogWarning(e, "Couldn't delete {Path}", path);
		}
	}

	[GeneratedRegex(@"^library-\d{4}-\d{2}-\d{2}\.db$")]
	private static partial Regex DailyFile();

	[GeneratedRegex(@"^library-before-.+\.db$")]
	private static partial Regex BeforeMigrationFile();
}
