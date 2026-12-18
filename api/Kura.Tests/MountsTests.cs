using Kura.Desktop;

namespace Kura.Tests;

public sealed class MountsTests
{
	private static readonly string[] MountInfo =
	[
		"22 1 0:21 / / rw,relatime shared:1 - btrfs /dev/nvme0n1p2 rw",
		"23 22 0:21 /@home /home rw,noatime shared:2 - btrfs /dev/nvme0n1p2 rw",
		"40 22 0:35 / /tmp rw,nosuid shared:15 - tmpfs tmpfs rw",
		"55 22 8:17 / /run/media/someone/My\\040Disk rw,nosuid shared:30 - exfat /dev/sdb1 rw",
		"56 22 8:18 / /home/someone/Pictures/archive rw shared:31 - ext4 /dev/sdc1 rw",
	];

	[Theory]
	[InlineData("/home/someone/Pictures/cats", "/home")]
	[InlineData("/home/someone/Pictures/archive/2024", "/home/someone/Pictures/archive")]
	[InlineData("/home/someone/Pictures/archived", "/home")]
	[InlineData("/run/media/someone/My Disk/photos", "/run/media/someone/My Disk")]
	[InlineData("/srv/images", "/")]
	public void A_files_trash_is_on_the_innermost_mount_holding_it(string path, string mountPoint) =>
		Assert.Equal(mountPoint, Mounts.MountPointOf(path, MountInfo));
}
