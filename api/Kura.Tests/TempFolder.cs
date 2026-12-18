namespace Kura.Tests;

public sealed class TempFolder : IDisposable
{
	public TempFolder()
	{
		Path = Directory.CreateTempSubdirectory("kura-test-").FullName;
	}

	public string Path { get; }

	public void Dispose()
	{
		if (Directory.Exists(Path))
		{
			Directory.Delete(Path, recursive: true);
		}
	}
}
