using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class AdditionTagConfiguration : IEntityTypeConfiguration<AdditionTag>
{
	public void Configure(EntityTypeBuilder<AdditionTag> additionTag)
	{
		additionTag.ToTable("addition_tag");
		additionTag.HasKey(t => new { t.AdditionId, t.TagId });

		additionTag.HasOne(t => t.Addition)
			.WithMany(a => a.Tags)
			.HasForeignKey(t => t.AdditionId)
			.OnDelete(DeleteBehavior.Cascade);
		additionTag.HasOne(t => t.Tag)
			.WithMany()
			.HasForeignKey(t => t.TagId)
			.OnDelete(DeleteBehavior.Cascade);

		additionTag.HasIndex(t => t.TagId);
	}
}
