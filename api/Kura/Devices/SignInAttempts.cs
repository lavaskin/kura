using System.Net;
using Kura.Http;

namespace Kura.Devices;

public sealed class SignInAttempts(TimeProvider time)
{
	public const int Allowed = 5;

	public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

	private readonly Dictionary<IPAddress, Tries> _tries = [];
	private readonly Lock _lock = new();

	public void Check(IPAddress? address)
	{
		lock (_lock)
		{
			var now = time.GetUtcNow();
			Forget(now);
			if (_tries.TryGetValue(Key(address), out var tries) && tries.Refused is { } until && until > now)
			{
				int minutes = (int)Math.Ceiling((until - now).TotalMinutes);
				throw new RefusedException(
					StatusCodes.Status429TooManyRequests,
					$"Too many wrong passwords. Try again in {(minutes == 1 ? "a minute" : $"{minutes} minutes")}.");
			}
		}
	}

	public void Failed(IPAddress? address)
	{
		lock (_lock)
		{
			var now = time.GetUtcNow();
			var key = Key(address);
			if (!_tries.TryGetValue(key, out var tries))
			{
				tries = new Tries();
				_tries[key] = tries;
			}

			tries.Wrong.RemoveAll(at => now - at >= Window);
			tries.Wrong.Add(now);
			if (tries.Wrong.Count >= Allowed)
			{
				tries.Wrong.Clear();
				tries.Refused = now + Window;
			}
		}
	}

	public void Succeeded(IPAddress? address)
	{
		lock (_lock)
		{
			_tries.Remove(Key(address));
		}
	}

	private void Forget(DateTimeOffset now)
	{
		foreach (var (key, tries) in _tries.ToList())
		{
			bool refused = tries.Refused is { } until && until > now;
			if (!refused && tries.Wrong.All(at => now - at >= Window))
			{
				_tries.Remove(key);
			}
		}
	}

	private static IPAddress Key(IPAddress? address) => address ?? IPAddress.None;

	private sealed class Tries
	{
		public List<DateTimeOffset> Wrong { get; } = [];

		public DateTimeOffset? Refused { get; set; }
	}
}
