using System.Text;

namespace Kura.Libraries;

public static class Slug
{
	private const string Fallback = "library";

	public static string Unique(string name, IEnumerable<string> taken)
	{
		var used = taken.ToHashSet(StringComparer.Ordinal);
		string slug = From(name);
		string candidate = slug;
		for (int n = 2; used.Contains(candidate); n++)
		{
			candidate = $"{slug}-{n}";
		}

		return candidate;
	}

	public static string From(string name)
	{
		var slug = new StringBuilder(name.Length);
		foreach (char c in name.Normalize(NormalizationForm.FormC))
		{
			if (char.IsLetterOrDigit(c))
			{
				slug.Append(char.ToLowerInvariant(c));
			}
			else if (slug.Length > 0 && slug[^1] != '-')
			{
				slug.Append('-');
			}
		}

		string trimmed = slug.ToString().TrimEnd('-');
		return trimmed.Length > 0 ? trimmed : Fallback;
	}
}
