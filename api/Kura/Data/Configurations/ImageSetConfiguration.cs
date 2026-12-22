using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class ImageSetConfiguration : IEntityTypeConfiguration<ImageSet>
{
	public void Configure(EntityTypeBuilder<ImageSet> set)
	{
		set.ToTable("image_set");
		set.HasKey(s => s.ImageSetId);
	}
}
