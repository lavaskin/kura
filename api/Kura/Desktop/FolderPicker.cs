using System.Text;
using Kura.Http;
using Tmds.DBus.Protocol;

namespace Kura.Desktop;

public sealed class FolderPicker(
	IConfiguration configuration,
	IHostApplicationLifetime lifetime,
	TimeProvider time,
	ILogger<FolderPicker> logger)
{
	public const string SessionBusSetting = "DBUS_SESSION_BUS_ADDRESS";

	private const string Portal = "org.freedesktop.portal.Desktop";
	private const string PortalPath = "/org/freedesktop/portal/desktop";
	private const string RequestInterface = "org.freedesktop.portal.Request";
	private const string ServiceUnknown = "org.freedesktop.DBus.Error.ServiceUnknown";
	private const string UnknownMethod = "org.freedesktop.DBus.Error.UnknownMethod";
	private const string UnknownInterface = "org.freedesktop.DBus.Error.UnknownInterface";
	private const uint Chosen = 0;
	private const uint Cancelled = 1;

	private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(5);

	public async Task<string?> ChooseAsync(string? from, CancellationToken cancellation)
	{
		using var connection = await ConnectAsync();
		using var until = CancellationTokenSource.CreateLinkedTokenSource(cancellation, lifetime.ApplicationStopping);
		string token = $"kura_{Guid.NewGuid():N}";
		string request = $"{PortalPath}/request/{connection.UniqueName![1..].Replace('.', '_')}/{token}";
		var answer = new TaskCompletionSource<PortalResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var watching = await connection.WatchSignalAsync(
			Portal, request, RequestInterface, "Response", ReadResponse,
			(Notification<PortalResponse> notification) =>
			{
				if (notification.HasValue)
				{
					answer.TrySetResult(notification.Value);
				}
				else
				{
					answer.TrySetException(notification.CompletionReason);
				}
			},
			ObserverFlags.EmitOnConnectionClosed | ObserverFlags.EmitOnConnectionFailed | ObserverFlags.EmitOnReaderFailed,
			emitOnCapturedContext: false);

		cancellation.ThrowIfCancellationRequested();
		PortalResponse response;
		try
		{
			await OpenAsync(connection, token, StartIn(from));
			response = await answer.Task.WaitAsync(until.Token);
		}
		catch (OperationCanceledException) when (until.IsCancellationRequested)
		{
			await CloseAsync(connection, request);
			if (!cancellation.IsCancellationRequested)
			{
				throw Refused("Couldn't choose a folder: kura is stopping.");
			}

			throw;
		}
		catch (DBusConnectionException exception)
		{
			logger.LogWarning(exception, "kura lost the session bus while the folder picker was open");
			throw Refused("Couldn't choose a folder: the desktop's session bus went away.");
		}

		return response switch
		{
			{ Code: Cancelled } => null,
			{ Code: Chosen, Uris: [string uri, ..] } => PathFrom(uri),
			_ => throw Refused("Couldn't choose a folder: the desktop closed the folder picker."),
		};
	}

	private async Task<DBusConnection> ConnectAsync()
	{
		string? address = configuration[SessionBusSetting];
		if (string.IsNullOrWhiteSpace(address))
		{
			throw CouldntOpen("kura isn't running in a desktop session.");
		}

		var connection = new DBusConnection(address);
		try
		{
			await connection.ConnectAsync();
			return connection;
		}
		catch (DBusConnectionException exception)
		{
			connection.Dispose();
			logger.LogWarning(exception, "kura couldn't reach the session bus at {Address}", address);
			throw CouldntOpen("kura couldn't reach the desktop's session bus.");
		}
	}

	private async Task OpenAsync(DBusConnection connection, string token, string? startIn)
	{
		try
		{
			await connection.CallMethodAsync(OpenFile(connection, token, startIn));
		}
		catch (DBusErrorReplyException exception) when (exception.ErrorName == ServiceUnknown)
		{
			throw CouldntOpen("no desktop portal answered.");
		}
		catch (DBusErrorReplyException exception) when (exception.ErrorName is UnknownMethod or UnknownInterface)
		{
			throw CouldntOpen("the desktop portal has no folder picker.");
		}
		catch (DBusErrorReplyException exception)
		{
			logger.LogWarning("The desktop portal didn't open a folder picker: {Error} {Message}", exception.ErrorName, exception.ErrorMessage);
			throw CouldntOpen("the desktop portal refused.");
		}
	}

	private static string? StartIn(string? from) =>
		FolderPaths.FromTyped(from ?? "") is { } folder && Directory.Exists(folder) ? folder : null;

	private static MessageBuffer OpenFile(DBusConnection connection, string token, string? startIn)
	{
		var options = new Dictionary<string, VariantValue>
		{
			["handle_token"] = token,
			["directory"] = true,
			["accept_label"] = "Choose",
		};
		if (startIn is not null)
		{
			options["current_folder"] = VariantValue.Array(Encoding.UTF8.GetBytes($"{startIn}\0"));
		}

		using var writer = connection.GetMessageWriter();
		writer.WriteMethodCallHeader(
			destination: Portal,
			path: PortalPath,
			@interface: "org.freedesktop.portal.FileChooser",
			member: "OpenFile",
			signature: "ssa{sv}");
		writer.WriteString("");
		writer.WriteString("Add a library");
		writer.WriteDictionary(options);
		return writer.CreateMessage();
	}

	private static PortalResponse ReadResponse(Message message, object? state)
	{
		var reader = message.GetBodyReader();
		uint code = reader.ReadUInt32();
		var results = reader.ReadDictionaryOfStringToVariantValue();
		return new PortalResponse(code, results.TryGetValue("uris", out var uris) ? uris.GetArray<string>() : []);
	}

	private async Task CloseAsync(DBusConnection connection, string request)
	{
		try
		{
			await connection.CallMethodAsync(Close(connection, request)).WaitAsync(CloseTimeout, time);
		}
		catch (Exception exception) when (exception is DBusExceptionBase or TimeoutException)
		{
			logger.LogWarning("The desktop portal didn't close the folder picker: {Error}", exception.Message);
		}
	}

	private static MessageBuffer Close(DBusConnection connection, string request)
	{
		using var writer = connection.GetMessageWriter();
		writer.WriteMethodCallHeader(destination: Portal, path: request, @interface: RequestInterface, member: "Close");
		return writer.CreateMessage();
	}

	private static string PathFrom(string uri) => FolderPaths.FromFileUri(uri)
		?? throw Refused($"Couldn't use that folder: kura can only add a folder on this machine, not {uri}.");

	private static RefusedException CouldntOpen(string reason) => Refused($"Couldn't open a folder picker: {reason}");

	private static RefusedException Refused(string message) => new(StatusCodes.Status502BadGateway, message);

	private sealed record PortalResponse(uint Code, string[] Uris);
}
