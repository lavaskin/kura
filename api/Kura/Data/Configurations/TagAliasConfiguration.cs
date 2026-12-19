using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class TagAliasConfiguration : IEntityTypeConfiguration<TagAlias>
{
	public void Configure(EntityTypeBuilder<TagAlias> alias)
	{
		alias.ToTable("tag_alias");
		alias.HasKey(a => a.Name);

		alias.HasOne(a => a.Tag)
			.WithMany(t => t.Aliases)
			.HasForeignKey(a => a.TagId)
			.OnDelete(DeleteBehavior.Cascade);

		alias.HasIndex(a => a.TagId);
	}
}
