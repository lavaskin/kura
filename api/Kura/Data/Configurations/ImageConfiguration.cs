using Kura.Indexing;
using Kura.Libraries;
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
		image.Property(i => i.Source).HasMaxLength(ImageSource.Longest);
		image.Property(i => i.PerceptualHash).HasMaxLength(PerceptualHashes.Bytes);

		image.HasIndex(i => i.Sha256).IsUnique();
		image.HasIndex(i => i.Md5);
		image.HasIndex(i => new { i.ImageSetId, i.SetPosition });

		image.HasOne(i => i.Set)
			.WithMany(s => s.Images)
			.HasForeignKey(i => i.ImageSetId)
			.OnDelete(DeleteBehavior.SetNull);
	}
}
