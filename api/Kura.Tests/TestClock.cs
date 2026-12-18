namespace Kura.Tests;

public sealed class TestClock(DateTimeOffset start) : TimeProvider
{
	private readonly long _startedAt = System.GetTimestamp();
	private long _skippedTicks;

	public override TimeZoneInfo LocalTimeZone { get; } = TimeZoneInfo.CreateCustomTimeZone("Test", start.Offset, "Test", "Test");

	public override DateTimeOffset GetUtcNow() =>
		start.ToUniversalTime() + System.GetElapsedTime(_startedAt) + TimeSpan.FromTicks(Interlocked.Read(ref _skippedTicks));

	public void Skip(TimeSpan by) => Interlocked.Add(ref _skippedTicks, by.Ticks);
}
