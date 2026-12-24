using System.Security.Cryptography;
using System.Text.Json;
using Kura.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Kura.Devices;

public sealed class Passwords(IOptions<KuraOptions> options, ILogger<Passwords> logger)
{
	public const int Shortest = 8;

	private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
	private static readonly object Owner = new();

	private readonly string _file = Path.Combine(options.Value.ConfigFolderOrDefault(), "sign-in.json");
	private readonly PasswordHasher<object> _hasher = new();
	private readonly Lock _lock = new();
	private Saved? _saved;
	private bool _loaded;

	public bool IsSet => Current() is not null;

	public string? Stamp => Current()?.Stamp;

	public string? StampFor(string password) =>
		Current() is { } saved && _hasher.VerifyHashedPassword(Owner, saved.Hash, password) != PasswordVerificationResult.Failed
			? saved.Stamp
			: null;

	public void Set(string? password)
	{
		if (password is null || password.Length < Shortest)
		{
			throw RefusedException.BadRequest($"Couldn't set the password: make it at least {Shortest} characters.");
		}

		Save(new Saved(_hasher.HashPassword(Owner, password), NewStamp()));
	}

	public void SignOutEverywhere()
	{
		lock (_lock)
		{
			var saved = Current() ?? throw RefusedException.Conflict("Couldn't sign every device out: kura has no password yet.");
			Save(saved with { Stamp = NewStamp() });
		}
	}

	public void Remove()
	{
		lock (_lock)
		{
			File.Delete(_file);
			_saved = null;
			_loaded = true;
		}
	}

	private Saved? Current()
	{
		lock (_lock)
		{
			if (!_loaded)
			{
				_saved = Load();
				_loaded = true;
			}

			return _saved;
		}
	}

	private Saved? Load()
	{
		if (!File.Exists(_file))
		{
			return null;
		}

		try
		{
			var saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(_file), Json);
			return saved is { Hash.Length: > 0, Stamp.Length: > 0 } ? saved : null;
		}
		catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
		{
			logger.LogError(e, "Couldn't read kura's password from {File}, so other devices can't sign in until it's set again.", _file);
			return null;
		}
	}

	private void Save(Saved saved)
	{
		lock (_lock)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
			string next = $"{_file}.next";
			File.Delete(next);
			var created = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
			if (!OperatingSystem.IsWindows())
			{
				created.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
			}

			using (var stream = new FileStream(next, created))
			{
				JsonSerializer.Serialize(stream, saved, Json);
			}

			File.Move(next, _file, overwrite: true);
			_saved = saved;
			_loaded = true;
		}
	}

	private static string NewStamp() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

	private sealed record Saved(string Hash, string Stamp);
}
