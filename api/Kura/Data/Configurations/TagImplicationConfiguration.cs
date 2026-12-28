using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class TagImplicationConfiguration : IEntityTypeConfiguration<TagImplication>
{
	public void Configure(EntityTypeBuilder<TagImplication> implication)
	{
		implication.ToTable("tag_implication");
		implication.HasKey(i => new { i.TagId, i.ImpliedTagId });

		implication.HasOne<Tag>()
			.WithMany()
			.HasForeignKey(i => i.TagId)
			.OnDelete(DeleteBehavior.Cascade);
		implication.HasOne<Tag>()
			.WithMany()
			.HasForeignKey(i => i.ImpliedTagId)
			.OnDelete(DeleteBehavior.Cascade);
	}
}
