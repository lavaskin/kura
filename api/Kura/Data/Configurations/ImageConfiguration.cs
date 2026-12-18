using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class ImageConfiguration : IEntityTypeConfiguration<Image>
{
	public void Configure(EntityTypeBuilder<Image> image)
	{
		image.ToTable("image");
		image.HasKey(i => i.ImageId);

		image.Property(i => i.Sha256).HasMaxLength(64);
		image.Property(i => i.Md5).HasMaxLength(32);

		image.HasIndex(i => i.Sha256).IsUnique();
		image.HasIndex(i => i.Md5);
	}
}
