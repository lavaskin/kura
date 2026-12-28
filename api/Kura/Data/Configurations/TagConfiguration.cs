using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class TagConfiguration : IEntityTypeConfiguration<Tag>
{
	public void Configure(EntityTypeBuilder<Tag> tag)
	{
		tag.ToTable("tag");
		tag.HasKey(t => t.TagId);

		tag.HasOne<Category>()
			.WithMany()
			.HasForeignKey(t => t.CategoryId)
			.OnDelete(DeleteBehavior.Restrict);

		tag.HasIndex(t => t.Name).IsUnique();
	}
}
