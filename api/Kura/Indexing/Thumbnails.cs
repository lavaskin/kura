using NetVips;

namespace Kura.Indexing;

public sealed class Thumbnails(string folder)
{
	public const int Size = 512;

	public string Folder { get; } = folder;

	public string PathOf(string sha256) => Path.Combine(Folder, sha256[..2], $"{sha256}.webp");

	public bool Exists(string sha256) => File.Exists(PathOf(sha256));

	public void Delete(string sha256) => File.Delete(PathOf(sha256));

	public byte[] Read(string sha256) => File.ReadAllBytes(PathOf(sha256));

	public void Save(string sha256, NetVips.Image thumbnail) =>
		Replace(sha256, partial => thumbnail.Webpsave(partial, q: 80, keep: Enums.ForeignKeep.Icc));

	public void Save(string sha256, byte[] webp) => Replace(sha256, partial => File.WriteAllBytes(partial, webp));

	private void Replace(string sha256, Action<string> write)
	{
		string path = PathOf(sha256);
		string folder = Path.GetDirectoryName(path)!;
		Directory.CreateDirectory(folder);
		string partial = Path.Combine(folder, $"{sha256}.{Guid.NewGuid():N}.webp");
		try
		{
			write(partial);
			File.Move(partial, path, overwrite: true);
		}
		finally
		{
			File.Delete(partial);
		}
	}
}
