namespace Kura.Libraries;

public static class NaturalOrder
{
	public static int Compare(string a, string b)
	{
		int ia = 0;
		int ib = 0;
		int lengthTie = 0;
		while (ia < a.Length && ib < b.Length)
		{
			if (char.IsAsciiDigit(a[ia]) && char.IsAsciiDigit(b[ib]))
			{
				int startA = ia;
				while (ia < a.Length && char.IsAsciiDigit(a[ia]))
				{
					ia++;
				}

				int startB = ib;
				while (ib < b.Length && char.IsAsciiDigit(b[ib]))
				{
					ib++;
				}

				var digitsA = a.AsSpan(startA, ia - startA);
				var digitsB = b.AsSpan(startB, ib - startB);
				var trimmedA = digitsA.TrimStart('0');
				var trimmedB = digitsB.TrimStart('0');
				int order = trimmedA.Length.CompareTo(trimmedB.Length);
				if (order != 0)
				{
					return order;
				}

				order = trimmedA.SequenceCompareTo(trimmedB);
				if (order != 0)
				{
					return order;
				}

				if (lengthTie == 0 && digitsA.Length != digitsB.Length)
				{
					lengthTie = digitsA.Length.CompareTo(digitsB.Length);
				}

				continue;
			}

			int charOrder = char.ToUpperInvariant(a[ia]).CompareTo(char.ToUpperInvariant(b[ib]));
			if (charOrder != 0)
			{
				return charOrder;
			}

			ia++;
			ib++;
		}

		if (ia != a.Length || ib != b.Length)
		{
			return ia == a.Length ? -1 : 1;
		}

		return lengthTie != 0 ? lengthTie : string.CompareOrdinal(a, b);
	}
}
