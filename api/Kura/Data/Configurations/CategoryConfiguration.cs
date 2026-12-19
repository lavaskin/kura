using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
	public void Configure(EntityTypeBuilder<Category> category)
	{
		category.ToTable("category");
		category.HasKey(c => c.CategoryId);

		category.HasIndex(c => c.Name).IsUnique();
	}
}
