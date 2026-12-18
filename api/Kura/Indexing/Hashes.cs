using System.Buffers;
using System.Security.Cryptography;

namespace Kura.Indexing;

public sealed record FileHashes(string Sha256, string Md5);

public static class Hashes
{
	private const int BufferSize = 1 << 20;

	public static FileHashes Of(string path)
	{
		using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, BufferSize, FileOptions.SequentialScan);
		using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
		using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
		byte[] buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
		try
		{
			int read;
			while ((read = stream.Read(buffer, 0, BufferSize)) > 0)
			{
				sha256.AppendData(buffer, 0, read);
				md5.AppendData(buffer, 0, read);
			}
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(buffer);
		}

		return new FileHashes(Convert.ToHexStringLower(sha256.GetHashAndReset()), Convert.ToHexStringLower(md5.GetHashAndReset()));
	}
}
