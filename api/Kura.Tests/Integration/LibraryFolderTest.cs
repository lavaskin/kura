using Kura.Data;
using Kura.Libraries;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace Kura.Tests.Integration;

public abstract class LibraryFolderTest : IAsyncLifetime
{
	private readonly TempFolder _library = new();
	private readonly TempFolder _config = new();
	private readonly List<KuraApp> _apps = [];

	protected string LibraryFolder => _library.Path;

	protected string ConfigFolder => _config.Path;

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

	protected async Task StopAsync(KuraApp app)
	{
		_apps.Remove(app);
		await app.DisposeAsync();
	}

	protected void RunSql(string sql)
	{
		using var connection = new SqliteConnection(LibraryDb.ConnectionString(Path.Combine(LibraryFolder, Library.KuraFolderName, "library.db")));
		connection.Open();
		using var command = connection.CreateCommand();
		command.CommandText = sql;
		command.ExecuteNonQuery();
	}
}
