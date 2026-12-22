using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Kura.Tests.Integration;

public sealed class RecordedLogs : ILoggerProvider
{
	private readonly ConcurrentQueue<(string Category, LogLevel Level)> _entries = new();

	public int Errors<T>() => _entries.Count(entry => entry.Category == typeof(T).FullName && entry.Level == LogLevel.Error);

	public ILogger CreateLogger(string categoryName) => new Recorder(this, categoryName);

	public void Dispose()
	{
	}

	private sealed class Recorder(RecordedLogs logs, string category) : ILogger
	{
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
			logs._entries.Enqueue((category, logLevel));
	}
}
