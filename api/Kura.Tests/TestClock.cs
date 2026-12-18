namespace Kura.Tests;

public sealed class TestClock(DateTimeOffset start) : TimeProvider
{
	private readonly long _startedAt = System.GetTimestamp();
	private long _skippedTicks;

	public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

	public override DateTimeOffset GetUtcNow() =>
		start + System.GetElapsedTime(_startedAt) + TimeSpan.FromTicks(Interlocked.Read(ref _skippedTicks));

	public void Skip(TimeSpan by) => Interlocked.Add(ref _skippedTicks, by.Ticks);
}
