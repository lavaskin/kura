using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class CategoryPrefixConfiguration : IEntityTypeConfiguration<CategoryPrefix>
{
	public void Configure(EntityTypeBuilder<CategoryPrefix> prefix)
	{
		prefix.ToTable("category_prefix");
		prefix.HasKey(p => p.Name);

		prefix.HasOne(p => p.Category)
			.WithMany(c => c.Prefixes)
			.HasForeignKey(p => p.CategoryId)
			.OnDelete(DeleteBehavior.Cascade);

		prefix.HasIndex(p => p.CategoryId);
	}
}
