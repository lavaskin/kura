using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class AdditionConfiguration : IEntityTypeConfiguration<Addition>
{
	public void Configure(EntityTypeBuilder<Addition> addition)
	{
		addition.ToTable("addition");
		addition.HasKey(a => a.AdditionId);

		addition.HasIndex(a => a.Folder);

		addition.HasOne<Image>()
			.WithMany()
			.HasForeignKey(a => a.FirstImageId)
			.OnDelete(DeleteBehavior.SetNull);

		addition.HasOne<ImageSet>()
			.WithMany()
			.HasForeignKey(a => a.ImageSetId)
			.OnDelete(DeleteBehavior.SetNull);
	}
}
