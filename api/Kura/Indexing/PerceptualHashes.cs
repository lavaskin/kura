using System.Numerics;
using NetVips;

namespace Kura.Indexing;

public static class PerceptualHashes
{
	public const int Bytes = Frequencies * Frequencies / 8;
	public const int LeastAlike = 70;
	public const int DefaultAlike = 75;

	private const int Side = 32;
	private const int Frequencies = 16;
	private const int Bits = Frequencies * Frequencies;
	private const double Flat = 2;

	private static readonly double[,] Cosines = MakeCosines();

	public static byte[] OfFile(string path)
	{
		using var image = NetVips.Image.NewFromFile(path, access: Enums.Access.Sequential);
		return Of(image);
	}

	public static byte[] Of(NetVips.Image image)
	{
		using var srgb = image.Colourspace(Enums.Interpretation.Srgb);
		using var opaque = srgb.HasAlpha() ? srgb.Flatten(background: [255, 255, 255]) : srgb.Copy();
		using var grey = opaque.Colourspace(Enums.Interpretation.Bw);
		using var small = grey.ThumbnailImage(Side, height: Side, size: Enums.Size.Force);
		using var band = small.ExtractBand(0);
		using var bytes = band.Cast(Enums.BandFormat.Uchar);
		return Hash(bytes.WriteToMemory<byte>());
	}

	public static int Distance(byte[] hash, byte[] other) => Distance(Words(hash), Words(other));

	public static int Distance(ulong[] hash, ulong[] other)
	{
		int distance = 0;
		for (int i = 0; i < hash.Length; i++)
		{
			distance += BitOperations.PopCount(hash[i] ^ other[i]);
		}

		return distance;
	}

	public static ulong[] Words(byte[] hash) => [.. Enumerable.Range(0, Bytes / sizeof(ulong)).Select(i => BitConverter.ToUInt64(hash, i * sizeof(ulong)))];

	public static bool HasDetail(byte[] hash) => hash.Length == Bytes && hash.Any(b => b != 0);

	public static int Alike(int distance) => (int)Math.Floor(100.0 * (Bits - distance) / Bits);

	public static int Furthest(int alike) => Bits * (100 - alike) / 100;

	public static byte[] Featureless() => new byte[Bytes];

	private static byte[] Hash(byte[] pixels)
	{
		var rows = new double[Side, Frequencies];
		for (int y = 0; y < Side; y++)
		{
			for (int u = 0; u < Frequencies; u++)
			{
				double sum = 0;
				for (int x = 0; x < Side; x++)
				{
					sum += pixels[(y * Side) + x] * Cosines[u, x];
				}

				rows[y, u] = sum;
			}
		}

		var coefficients = new double[Bits];
		for (int v = 0; v < Frequencies; v++)
		{
			for (int u = 0; u < Frequencies; u++)
			{
				double sum = 0;
				for (int y = 0; y < Side; y++)
				{
					sum += rows[y, u] * Cosines[v, y];
				}

				coefficients[(v * Frequencies) + u] = sum / Side;
			}
		}

		var detail = coefficients[1..];
		if (detail.Max(Math.Abs) < Flat)
		{
			return Featureless();
		}

		Array.Sort(detail);
		double median = detail[detail.Length / 2];
		var hash = new byte[Bytes];
		for (int i = 0; i < Bits; i++)
		{
			if (coefficients[i] > median)
			{
				hash[i / 8] |= (byte)(1 << (i % 8));
			}
		}

		return hash;
	}

	private static double[,] MakeCosines()
	{
		var cosines = new double[Frequencies, Side];
		for (int u = 0; u < Frequencies; u++)
		{
			for (int x = 0; x < Side; x++)
			{
				cosines[u, x] = Math.Cos(((2 * x) + 1) * u * Math.PI / (2 * Side));
			}
		}

		return cosines;
	}
}
