using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class BucketConfiguration : IEntityTypeConfiguration<Bucket>
{
	public void Configure(EntityTypeBuilder<Bucket> bucket)
	{
		bucket.ToTable("bucket");
		bucket.HasKey(b => b.Position);
		bucket.Property(b => b.Position).ValueGeneratedNever();

		bucket.HasOne(b => b.Tag)
			.WithMany()
			.HasForeignKey(b => b.TagId)
			.OnDelete(DeleteBehavior.Cascade);

		bucket.HasIndex(b => b.TagId).IsUnique();
	}
}
