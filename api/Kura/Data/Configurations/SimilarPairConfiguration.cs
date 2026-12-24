using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class SimilarPairConfiguration : IEntityTypeConfiguration<SimilarPair>
{
	public void Configure(EntityTypeBuilder<SimilarPair> pair)
	{
		pair.ToTable("similar_pair");
		pair.HasKey(p => new { p.ImageId, p.OtherImageId });

		pair.HasOne(p => p.Image)
			.WithMany()
			.HasForeignKey(p => p.ImageId)
			.OnDelete(DeleteBehavior.Cascade);
		pair.HasOne(p => p.Other)
			.WithMany()
			.HasForeignKey(p => p.OtherImageId)
			.OnDelete(DeleteBehavior.Cascade);

		pair.HasIndex(p => p.OtherImageId);
	}
}
