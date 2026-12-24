using System.Text;
using Kura.Desktop;

namespace Kura.Tests;

public sealed class TrashTests
{
	[Fact]
	public void Long_file_names_are_truncated_on_utf8_boundaries_with_room_for_collision_suffixes_and_trashinfo_regression_246_to_255_byte_names_failed_to_delete()
	{
		string ascii = $"{new string('a', 246)}.png";
		string japanese = $"{new string('あ', 82)}.png";
		string emoji = $"{string.Concat(Enumerable.Repeat("\U0001F3A8", 62))}.png";
		string longExtension = $"a.{new string('x', 248)}";
		string dotfile = $".{new string('d', 249)}";

		foreach (string name in new[] { ascii, japanese, emoji, longExtension, dotfile })
		{
			string first = Trash.EntryName(name, 1);
			string second = Trash.EntryName(name, 2);

			Assert.True(Encoding.UTF8.GetByteCount($"{first}.trashinfo") <= 255);
			Assert.True(Encoding.UTF8.GetByteCount($"{second}.trashinfo") <= 255);
			Assert.NotEqual(first, second);
		}

		Assert.EndsWith(".png", Trash.EntryName(ascii, 1), StringComparison.Ordinal);
		Assert.EndsWith(".2.png", Trash.EntryName(ascii, 2), StringComparison.Ordinal);
		Assert.EndsWith(".png", Trash.EntryName(japanese, 1), StringComparison.Ordinal);
		Assert.EndsWith(".2.png", Trash.EntryName(emoji, 2), StringComparison.Ordinal);
		Assert.Equal("photo.png", Trash.EntryName("photo.png", 1));
		Assert.Equal("photo.2.png", Trash.EntryName("photo.png", 2));
	}
}
