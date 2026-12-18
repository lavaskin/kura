using Tmds.DBus.Protocol;

namespace Kura.Tests.Integration;

public sealed record PickerAnswer(uint Code, params string[] Uris);

public sealed record PickerOpened(string Title, bool Directory, string? StartsIn);

public sealed class StandInPortal : IPathMethodHandler, IDisposable
{
	private const string RequestInterface = "org.freedesktop.portal.Request";

	private readonly DBusConnection _connection;
	private readonly TaskCompletionSource<PickerOpened> _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly TaskCompletionSource<string> _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private string? _request;

	private StandInPortal(DBusConnection connection)
	{
		_connection = connection;
	}

	public PickerAnswer? Answer { get; set; }

	public Task<PickerOpened> Opened => _opened.Task;

	public Task<string> Closed => _closed.Task;

	public string Path => "/org/freedesktop/portal/desktop";

	public bool HandlesChildPaths => true;

	public static async Task<StandInPortal> StartAsync(SessionBus bus)
	{
		var connection = new DBusConnection(bus.Address);
		await connection.ConnectAsync();
		var portal = new StandInPortal(connection);
		connection.AddMethodHandler(portal);
		await connection.RequestNameAsync("org.freedesktop.portal.Desktop");
		return portal;
	}

	public ValueTask HandleMethodAsync(MethodContext context)
	{
		var request = context.Request;
		switch ((request.InterfaceAsString, request.MemberAsString))
		{
			case ("org.freedesktop.portal.FileChooser", "OpenFile"):
				Open(context);
				break;
			case (RequestInterface, "Close") when request.PathAsString is { } closing && closing == _request:
				using (var writer = context.CreateReplyWriter(null))
				{
					context.Reply(writer.CreateMessage());
				}

				_closed.TrySetResult(closing);
				break;
			default:
				context.ReplyUnknownMethodError();
				break;
		}

		return default;
	}

	public void Dispose() => _connection.Dispose();

	private void Open(MethodContext context)
	{
		var reader = context.Request.GetBodyReader();
		reader.ReadString();
		string title = reader.ReadString();
		var options = reader.ReadDictionaryOfStringToVariantValue();
		string sender = context.Request.SenderAsString!;
		_request = $"{Path}/request/{sender[1..].Replace('.', '_')}/{options["handle_token"].GetString()}";

		using (var reply = context.CreateReplyWriter("o"))
		{
			reply.WriteObjectPath(_request);
			context.Reply(reply.CreateMessage());
		}

		_opened.TrySetResult(new PickerOpened(
			title,
			options.TryGetValue("directory", out var directory) && directory.GetBool(),
			options.TryGetValue("current_folder", out var folder) ? System.Text.Encoding.UTF8.GetString(folder.GetArray<byte>()) : null));

		if (Answer is { } answer)
		{
			using var signal = _connection.GetMessageWriter();
			signal.WriteSignalHeader(path: _request, @interface: RequestInterface, member: "Response", signature: "ua{sv}");
			signal.WriteUInt32(answer.Code);
			signal.WriteDictionary(new Dictionary<string, VariantValue> { ["uris"] = VariantValue.Array(answer.Uris) });
			_connection.TrySendMessage(signal.CreateMessage());
		}
	}
}
