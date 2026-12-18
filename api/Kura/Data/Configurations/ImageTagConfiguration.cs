using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class ImageTagConfiguration : IEntityTypeConfiguration<ImageTag>
{
	public void Configure(EntityTypeBuilder<ImageTag> imageTag)
	{
		imageTag.ToTable("image_tag");
		imageTag.HasKey(t => new { t.ImageId, t.TagId });

		imageTag.HasOne(t => t.Image)
			.WithMany(i => i.Tags)
			.HasForeignKey(t => t.ImageId)
			.OnDelete(DeleteBehavior.Cascade);
		imageTag.HasOne(t => t.Tag)
			.WithMany()
			.HasForeignKey(t => t.TagId)
			.OnDelete(DeleteBehavior.Cascade);

		imageTag.HasIndex(t => t.TagId);
	}
}
