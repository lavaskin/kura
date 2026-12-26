using System.Globalization;
using System.Text.RegularExpressions;
using Kura.Data;
using Kura.Http;
using Kura.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static SQLitePCL.raw;

namespace Kura.Libraries;

public sealed record SwappedDatabase(string? Replaced, string? MovedAside);

public sealed partial class Snapshots(string folder, string databasePath, TimeProvider time, ILogger<Snapshots> logger) : IAsyncDisposable
{
	public const string RestoreRefusal = "Couldn't restore the snapshot";

	private const int DailyKept = 14;
	private const int BeforeMigrationKept = 3;
	private const int BeforeRestoreKept = 3;
	private const string Partial = ".partial";
	private const string Restoring = ".restoring";
	private const string StampFormat = "yyyy-MM-dd-HHmmss";

	private static readonly string[] Journals = ["-wal", "-shm"];

	private readonly SemaphoreSlim _making = new(1, 1);
	private readonly CancellationTokenSource _closing = new();
	private readonly Lock _dailyLock = new();
	private DateOnly? _triedDay;
	private Task _daily = Task.CompletedTask;
	private SnapshotFailureResponse? _dailyFailure;

	private enum Schema
	{
		Current,
		Older,
		Newer,
		NotKura,
	}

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

		return new SnapshotListResponse(Folder, DailyKept, BeforeMigrationKept, BeforeRestoreKept, failure, Made());
	}

	public async Task<string> PrepareRestoreAsync(string? fileName, CancellationToken cancellation)
	{
		if (string.IsNullOrEmpty(fileName))
		{
			throw RefusedException.BadRequest($"{RestoreRefusal}: choose one of the library's snapshots.");
		}

		if (!Directory.Exists(Folder) || !Listed(fileName))
		{
			throw RefusedException.NotFound($"{RestoreRefusal}: the library has no snapshot called {fileName}.");
		}

		string prepared = databasePath + Restoring;
		await _making.WaitAsync(cancellation);
		try
		{
			TryDelete(prepared);
			File.Copy(Path.Combine(Folder, fileName), prepared);
		}
		catch (Exception e) when (e is IOException or UnauthorizedAccessException)
		{
			logger.LogError(e, "Couldn't copy the snapshot {FileName} to {Path}", fileName, prepared);
			TryDelete(prepared);
			throw RefusedException.Conflict($"{RestoreRefusal}: kura couldn't copy it into {Path.GetDirectoryName(databasePath)}.");
		}
		finally
		{
			_making.Release();
		}

		try
		{
			await CheckAsync(fileName, prepared, cancellation);
			return prepared;
		}
		catch
		{
			TryDelete(prepared);
			throw;
		}
	}

	public void Discard(string prepared) => TryDelete(prepared);

	public async Task<SwappedDatabase> SwapInAsync(string prepared)
	{
		await _making.WaitAsync();
		try
		{
			string? replaced = null;
			string? movedAside = null;
			if (File.Exists(databasePath))
			{
				try
				{
					replaced = Unique("library-replaced");
					await MakeLockedAsync(replaced, SnapshotKind.BeforeRestore, BeforeRestoreKept, CancellationToken.None);
					LibraryDb.ClearPool(databasePath);
				}
				catch (Exception e)
				{
					logger.LogWarning(e, "Couldn't snapshot the database at {Path} before restoring a snapshot over it, so it's moved aside", databasePath);
					replaced = null;
					LibraryDb.ClearPool(databasePath);
					movedAside = MoveAside();
				}
			}

			foreach (string journal in Journals)
			{
				File.Delete(databasePath + journal);
			}

			File.Move(prepared, databasePath, overwrite: true);
			return new SwappedDatabase(replaced, movedAside);
		}
		finally
		{
			_making.Release();
		}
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
		: BeforeRestoreFile().IsMatch(fileName) ? SnapshotKind.BeforeRestore
		: null;

	private static string ReadOnly(string path) => new SqliteConnectionStringBuilder
	{
		DataSource = path,
		Mode = SqliteOpenMode.ReadOnly,
		Pooling = false,
	}.ToString();

	private static Schema SchemaOf(SqliteConnection connection)
	{
		using var tables = connection.CreateCommand();
		tables.CommandText = "SELECT count(*) FROM sqlite_master WHERE type = 'table' AND name IN ('__EFMigrationsHistory', 'library_settings')";
		if ((long)tables.ExecuteScalar()! != 2)
		{
			return Schema.NotKura;
		}

		using var history = connection.CreateCommand();
		history.CommandText = "SELECT MigrationId FROM __EFMigrationsHistory";
		var applied = new HashSet<string>(StringComparer.Ordinal);
		using (var reader = history.ExecuteReader())
		{
			while (reader.Read())
			{
				applied.Add(reader.GetString(0));
			}
		}

		return applied.Count == 0 ? Schema.NotKura
			: !applied.IsSubsetOf(LibraryDb.Migrations) ? Schema.Newer
			: applied.Count < LibraryDb.Migrations.Count ? Schema.Older
			: Schema.Current;
	}

	private bool Listed(string fileName) =>
		KindOf(fileName) is not null
		&& new DirectoryInfo(Folder).EnumerateFiles("*.db").Any(file => file.Name == fileName);

	private List<SnapshotResponse> Made()
	{
		if (!Directory.Exists(Folder))
		{
			return [];
		}

		return [.. new DirectoryInfo(Folder).EnumerateFiles("*.db")
			.Select(Read)
			.OfType<SnapshotResponse>()
			.OrderByDescending(snapshot => snapshot.MadeAt)
			.ThenByDescending(snapshot => snapshot.FileName, StringComparer.Ordinal)];
	}

	private SnapshotResponse? Read(FileInfo file)
	{
		if (KindOf(file.Name) is not { } kind)
		{
			return null;
		}

		try
		{
			return new SnapshotResponse(file.Name, kind, file.LastWriteTimeUtc, file.Length, Upgrades(file.FullName));
		}
		catch (FileNotFoundException)
		{
			return null;
		}
	}

	private bool Upgrades(string path)
	{
		try
		{
			using var connection = new SqliteConnection(ReadOnly(path));
			connection.Open();
			return SchemaOf(connection) == Schema.Older;
		}
		catch (SqliteException e)
		{
			logger.LogDebug(e, "Couldn't read which migrations the snapshot at {Path} has", path);
			return false;
		}
	}

	private async Task CheckAsync(string fileName, string prepared, CancellationToken cancellation)
	{
		Schema schema;
		try
		{
			await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
			{
				DataSource = prepared,
				Mode = SqliteOpenMode.ReadWrite,
				Pooling = false,
			}.ToString());
			await connection.OpenAsync(cancellation);
			await using var integrity = connection.CreateCommand();
			integrity.CommandText = "PRAGMA integrity_check";
			if (await integrity.ExecuteScalarAsync(cancellation) is not "ok" and var found)
			{
				logger.LogWarning("The snapshot {FileName} failed SQLite's integrity check: {Found}", fileName, found);
				throw Damaged();
			}

			schema = SchemaOf(connection);
		}
		catch (SqliteException e)
		{
			logger.LogWarning(e, "Couldn't read the snapshot {FileName}", fileName);
			throw Damaged();
		}

		if (schema == Schema.NotKura)
		{
			throw RefusedException.Conflict($"{RestoreRefusal}: it isn't a kura library's database.");
		}

		if (schema == Schema.Newer)
		{
			throw RefusedException.Conflict($"{RestoreRefusal}: a newer version of kura made it, with changes to the database this one doesn't know. Update kura, then restore it.");
		}
	}

	private static RefusedException Damaged() =>
		RefusedException.Conflict($"{RestoreRefusal}: it's damaged, so SQLite can't read all of it.");

	private string Unique(string prefix)
	{
		string stamp = time.GetLocalNow().ToString(StampFormat, CultureInfo.InvariantCulture);
		string name = $"{prefix}-{stamp}.db";
		for (int copy = 1; File.Exists(Path.Combine(Folder, name)); copy++)
		{
			name = $"{prefix}-{stamp}-{copy}.db";
		}

		return name;
	}

	private string MoveAside()
	{
		Directory.CreateDirectory(Folder);
		string aside = Path.Combine(Folder, Unique("library-broken"));
		File.Move(databasePath, aside);
		foreach (string journal in Journals)
		{
			if (File.Exists(databasePath + journal))
			{
				File.Move(databasePath + journal, aside + journal);
			}
		}

		return aside;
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
			await MakeLockedAsync(name, kind, kept, cancellation);
		}
		finally
		{
			_making.Release();
		}
	}

	private async Task MakeLockedAsync(string name, SnapshotKind kind, int kept, CancellationToken cancellation)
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

			File.SetLastWriteTimeUtc(partial, time.GetUtcNow().UtcDateTime);
			File.Move(partial, path);
		}
		catch
		{
			TryDelete(partial);
			throw;
		}

		Prune(kind, kept);
	}

	private void Prune(SnapshotKind kind, int kept)
	{
		var old = Directory.EnumerateFiles(Folder, "*.db")
			.Where(path => KindOf(Path.GetFileName(path)) == kind)
			.OrderByDescending(path => MadeOrder(Path.GetFileName(path)), StringComparer.Ordinal)
			.Skip(kept);
		foreach (string path in old)
		{
			TryDelete(path);
		}
	}

	private static string MadeOrder(string fileName) =>
		ReplacedCopy().Match(fileName) is { Success: true } replaced
			? $"{replaced.Groups["stamp"].Value}-{replaced.Groups["copy"].Value.PadLeft(9, '0')}"
			: fileName;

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

	[GeneratedRegex(@"^library-replaced-.+\.db$")]
	private static partial Regex BeforeRestoreFile();

	[GeneratedRegex(@"^library-replaced-(?<stamp>\d{4}-\d{2}-\d{2}-\d{6})(?:-(?<copy>\d{1,9}))?\.db$")]
	private static partial Regex ReplacedCopy();
}
