using System.Globalization;
using Kura.Data;
using Kura.Http;
using Microsoft.EntityFrameworkCore;

namespace Kura.Libraries;

public static class ImageSource
{
	public const int Longest = 2000;

	public static string? LinkIn(string? source)
	{
		string address = source?.Trim() ?? "";
		return address.Length <= Longest && IsWebAddress(address) ? address : null;
	}

	public static string? Read(string? source)
	{
		string address = source?.Trim() ?? "";
		if (address.Length == 0)
		{
			return null;
		}

		if (address.Length > Longest)
		{
			throw RefusedException.BadRequest(string.Create(
				CultureInfo.InvariantCulture,
				$"Couldn't save the source: it's longer than {Longest:N0} characters."));
		}

		return IsWebAddress(address)
			? address
			: throw RefusedException.BadRequest("Couldn't save the source: it needs to be a web address, starting with http:// or https://.");
	}

	public static async Task FillAsync(LibraryDb db, int imageId, string? source, CancellationToken cancellation)
	{
		if (source is not null)
		{
			await db.Images
				.Where(i => i.ImageId == imageId && i.Source == null)
				.ExecuteUpdateAsync(set => set.SetProperty(i => i.Source, source), cancellation);
		}
	}

	private static bool IsWebAddress(string address) =>
		Uri.TryCreate(address, UriKind.Absolute, out var uri)
		&& (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
