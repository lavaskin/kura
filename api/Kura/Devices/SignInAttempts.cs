using System.Net;
using Kura.Http;

namespace Kura.Devices;

public sealed class SignInAttempts(TimeProvider time)
{
	public const int Allowed = 5;

	public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

	private readonly Dictionary<IPAddress, Tries> _tries = [];
	private readonly SemaphoreSlim _one = new(1, 1);

	public async Task<Attempt> BeginAsync(IPAddress? address, CancellationToken cancellationToken)
	{
		await _one.WaitAsync(cancellationToken);
		try
		{
			var key = address ?? IPAddress.None;
			RefuseIfLockedOut(key);
			return new Attempt(this, key);
		}
		catch
		{
			_one.Release();
			throw;
		}
	}

	private void RefuseIfLockedOut(IPAddress key)
	{
		var now = time.GetUtcNow();
		Forget(now);
		if (_tries.TryGetValue(key, out var tries) && tries.Refused is { } until && until > now)
		{
			int minutes = (int)Math.Ceiling((until - now).TotalMinutes);
			throw RefusedException.TooManyRequests(
				$"Couldn't sign in: too many wrong passwords. Try again in {(minutes == 1 ? "a minute" : $"{minutes} minutes")}.");
		}
	}

	private void Fail(IPAddress key)
	{
		var now = time.GetUtcNow();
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

	public sealed class Attempt(SignInAttempts attempts, IPAddress key) : IDisposable
	{
		private bool _ended;

		public void Failed() => attempts.Fail(key);

		public void Succeeded() => attempts._tries.Remove(key);

		public void Dispose()
		{
			if (!_ended)
			{
				_ended = true;
				attempts._one.Release();
			}
		}
	}

	private sealed class Tries
	{
		public List<DateTimeOffset> Wrong { get; } = [];

		public DateTimeOffset? Refused { get; set; }
	}
}
