using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;

namespace Kura.Data;

public sealed class LibraryDb(DbContextOptions<LibraryDb> options) : DbContext(options)
{
	private const string ShuffleFunction = "kura_shuffle";
	private const string LowerFunction = "kura_lower";
	private const string FileNameFunction = "kura_file_name";

	private static readonly SqlFunctions Functions = new();

	private static readonly Lazy<IReadOnlySet<string>> Known = new(() =>
	{
		using var db = Open("library.db");
		return db.Database.GetMigrations().ToHashSet(StringComparer.Ordinal);
	});

	private Action? _closed;

	public DbSet<Image> Images => Set<Image>();

	public DbSet<ImageSet> ImageSets => Set<ImageSet>();

	public DbSet<LibraryFile> Files => Set<LibraryFile>();

	public DbSet<DeletedImage> DeletedImages => Set<DeletedImage>();

	public DbSet<SimilarPair> SimilarPairs => Set<SimilarPair>();

	public DbSet<NotDuplicate> NotDuplicates => Set<NotDuplicate>();

	public DbSet<Tag> Tags => Set<Tag>();

	public DbSet<TagAlias> TagAliases => Set<TagAlias>();

	public DbSet<TagImplication> TagImplications => Set<TagImplication>();

	public DbSet<ImageTag> ImageTags => Set<ImageTag>();

	public DbSet<Category> Categories => Set<Category>();

	public DbSet<CategoryPrefix> CategoryPrefixes => Set<CategoryPrefix>();

	public DbSet<LibrarySettings> Settings => Set<LibrarySettings>();

	public DbSet<ImportChoice> ImportChoices => Set<ImportChoice>();

	public DbSet<ImportChoiceTag> ImportChoiceTags => Set<ImportChoiceTag>();

	public DbSet<TriagePreset> TriagePresets => Set<TriagePreset>();

	public DbSet<Bucket> Buckets => Set<Bucket>();

	public DbSet<TidyMove> TidyMoves => Set<TidyMove>();

	public DbSet<TidyFolder> TidyFolders => Set<TidyFolder>();

	public DbSet<Addition> Additions => Set<Addition>();

	public DbSet<AdditionTag> AdditionTags => Set<AdditionTag>();

	public DbSet<AddedFile> AddedFiles => Set<AddedFile>();

	public DbSet<SuggestedTag> SuggestedTags => Set<SuggestedTag>();

	public DbSet<Suggestion> Suggestions => Set<Suggestion>();

	public DbSet<DanbooruLookup> DanbooruLookups => Set<DanbooruLookup>();

	public Task<int> DefaultCategoryIdAsync(CancellationToken cancellation) =>
		Settings.Select(s => s.DefaultCategoryId).SingleAsync(cancellation);

	public Task<bool> RatingsOnAsync(CancellationToken cancellation) =>
		Settings.Select(s => s.Ratings).SingleAsync(cancellation);

	public Task<bool> SuggestionsOnAsync(CancellationToken cancellation) =>
		Settings.Select(s => s.Suggestions).SingleAsync(cancellation);

	public Task<bool> SuggestExistingOnlyAsync(CancellationToken cancellation) =>
		Settings.Select(s => s.SuggestExistingOnly).SingleAsync(cancellation);

	public async Task<IAsyncDisposable?> BeginReadTransactionAsync(CancellationToken cancellation)
	{
		if (Database.CurrentTransaction is not null)
		{
			return null;
		}

		await Database.OpenConnectionAsync(cancellation);
		var sqlite = ((SqliteConnection)Database.GetDbConnection()).BeginTransaction(deferred: true);
		try
		{
			var ef = await Database.UseTransactionAsync(sqlite, cancellation);
			return new ReadTransaction(ef, sqlite);
		}
		catch
		{
			await sqlite.DisposeAsync();
			throw;
		}
	}

	public static LibraryDb Open(string databasePath, Action? closed = null) => new(new DbContextOptionsBuilder<LibraryDb>()
		.UseSqlite(ConnectionString(databasePath), sqlite => sqlite.UseParameterizedCollectionMode(ParameterTranslationMode.Parameter))
		.AddInterceptors(Functions)
		.Options)
	{
		_closed = closed,
	};

	public static IReadOnlySet<string> Migrations => Known.Value;

	public static string ConnectionString(string databasePath) => new SqliteConnectionStringBuilder
	{
		DataSource = databasePath,
		ForeignKeys = true,
		DefaultTimeout = 30,
	}.ToString();

	public static void ClearPool(string databasePath)
	{
		using var connection = new SqliteConnection(ConnectionString(databasePath));
		SqliteConnection.ClearPool(connection);
	}

	public static long Shuffle(int imageId, int seed)
	{
		ulong z = ((ulong)(uint)seed << 32 | (uint)imageId) + 0x9E3779B97F4A7C15UL;
		z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
		z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
		return (long)((z ^ (z >> 31)) >> 1);
	}

	public static string Lower(string text) => text.ToLowerInvariant();

	public static string FileName(string path) => Path.GetFileName(path);

	public override void Dispose()
	{
		base.Dispose();
		Interlocked.Exchange(ref _closed, null)?.Invoke();
	}

	public override async ValueTask DisposeAsync()
	{
		await base.DisposeAsync();
		Interlocked.Exchange(ref _closed, null)?.Invoke();
	}

	protected override void OnModelCreating(ModelBuilder modelBuilder)
	{
		modelBuilder.ApplyConfigurationsFromAssembly(typeof(LibraryDb).Assembly);
		modelBuilder.HasDbFunction(() => Shuffle(default, default)).HasName(ShuffleFunction);
		modelBuilder.HasDbFunction(() => Lower(default!)).HasName(LowerFunction);
		modelBuilder.HasDbFunction(() => FileName(default!)).HasName(FileNameFunction);
	}

	private sealed class SqlFunctions : DbConnectionInterceptor
	{
		public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) => Register(connection);

		public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
		{
			Register(connection);
			return Task.CompletedTask;
		}

		private static void Register(DbConnection connection)
		{
			var sqlite = (SqliteConnection)connection;
			sqlite.CreateFunction<long, long, long>(ShuffleFunction, (imageId, seed) => Shuffle((int)imageId, (int)seed), isDeterministic: true);
			sqlite.CreateFunction<string, string>(LowerFunction, Lower, isDeterministic: true);
			sqlite.CreateFunction<string, string>(FileNameFunction, FileName, isDeterministic: true);
		}
	}

	private sealed class ReadTransaction(IDbContextTransaction? ef, SqliteTransaction sqlite) : IAsyncDisposable
	{
		public async ValueTask DisposeAsync()
		{
			if (ef is not null)
			{
				await ef.DisposeAsync();
			}

			await sqlite.DisposeAsync();
		}
	}
}
