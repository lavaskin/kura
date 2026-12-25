using Kura.Data;
using Kura.Libraries;
using Kura.Models;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace Kura.Tests.Integration;

public abstract class LibraryFolderTest : IAsyncLifetime
{
	private readonly TempFolder _library = new();
	private readonly TempFolder _config = new();
	private readonly List<KuraApp> _apps = [];

	protected string LibraryFolder => _library.Path;

	protected string ConfigFolder => _config.Path;

	protected string Database => Path.Combine(LibraryFolder, Library.KuraFolderName, "library.db");

	public Task InitializeAsync() => Task.CompletedTask;

	public async Task DisposeAsync()
	{
		foreach (var app in _apps)
		{
			await app.DisposeAsync();
		}

		_library.Dispose();
		_config.Dispose();
	}

	protected KuraApp Start(
		string? pauseCommand = null,
		TimeProvider? time = null,
		string? sessionBus = null,
		Action<IServiceCollection>? services = null,
		bool network = false)
	{
		var app = new KuraApp(_config.Path, pauseCommand, time, sessionBus, services, network);
		_apps.Add(app);
		return app;
	}

	protected async Task<(KuraApp Kura, LibraryResponse Library, Dictionary<string, int> Ids)> StartIndexedAsync(int images)
	{
		var kura = Start();
		var library = await kura.AddLibrary(LibraryFolder);
		await kura.Indexed(library.Id, images);
		return (kura, library, (await kura.Images(library.Id)).ToDictionary(i => i.FileName, i => i.Id));
	}

	protected async Task StopAsync(KuraApp app)
	{
		_apps.Remove(app);
		await app.DisposeAsync();
	}

	protected void RunSql(string sql)
	{
		using var connection = new SqliteConnection(LibraryDb.ConnectionString(Database));
		connection.Open();
		using var command = connection.CreateCommand();
		command.CommandText = sql;
		command.ExecuteNonQuery();
	}

	protected void RollBackBefore(string migration, string? sql = null)
	{
		using (var db = LibraryDb.Open(Database))
		{
			var migrations = db.Database.GetMigrations().ToList();
			db.GetService<IMigrator>().Migrate(migrations[migrations.FindIndex(m => m.EndsWith(migration, StringComparison.Ordinal)) - 1]);
		}

		if (sql is not null)
		{
			RunSql(sql);
		}

		ClearPool(Database);
	}

	protected static void ClearPool(string database) =>
		SqliteConnection.ClearPool(new SqliteConnection(LibraryDb.ConnectionString(database)));

	protected void MakeImages(IEnumerable<string> files)
	{
		int seed = 0;
		foreach (string file in files)
		{
			TestMedia.Image(LibraryFolder, file, ++seed);
		}
	}

	protected List<string> OnDisk() =>
	[
		.. Directory.GetFiles(LibraryFolder, "*.png", SearchOption.AllDirectories)
			.Select(path => Path.GetRelativePath(LibraryFolder, path))
			.Where(path => !path.StartsWith(Library.KuraFolderName, StringComparison.Ordinal))
			.Order(StringComparer.Ordinal),
	];
}
