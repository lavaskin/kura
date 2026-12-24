namespace Kura.Libraries;

public static class ImageSource
{
	public const int Longest = 2000;

	public static string? LinkIn(string? source)
	{
		string address = source?.Trim() ?? "";
		return address.Length <= Longest
			&& Uri.TryCreate(address, UriKind.Absolute, out var uri)
			&& (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
				? address
				: null;
	}
}
