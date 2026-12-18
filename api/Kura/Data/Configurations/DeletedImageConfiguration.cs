using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class DeletedImageConfiguration : IEntityTypeConfiguration<DeletedImage>
{
	public void Configure(EntityTypeBuilder<DeletedImage> deleted)
	{
		deleted.ToTable("deleted_image");
		deleted.HasKey(d => d.Sha256);

		deleted.Property(d => d.Sha256).HasMaxLength(64);
	}
}
