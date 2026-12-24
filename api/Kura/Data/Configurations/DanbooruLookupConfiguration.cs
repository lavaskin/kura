using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class DanbooruLookupConfiguration : IEntityTypeConfiguration<DanbooruLookup>
{
	public void Configure(EntityTypeBuilder<DanbooruLookup> lookup)
	{
		lookup.ToTable("danbooru_lookup");
		lookup.HasKey(l => l.ImageId);
		lookup.Property(l => l.ImageId).ValueGeneratedNever();

		lookup.HasOne(l => l.Image)
			.WithOne(i => i.Lookup)
			.HasForeignKey<DanbooruLookup>(l => l.ImageId)
			.OnDelete(DeleteBehavior.Cascade);
	}
}
