using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class SuggestedTagConfiguration : IEntityTypeConfiguration<SuggestedTag>
{
	public void Configure(EntityTypeBuilder<SuggestedTag> suggested)
	{
		suggested.ToTable("suggested_tag");
		suggested.HasKey(s => s.SuggestedTagId);
		suggested.HasIndex(s => s.Name).IsUnique();
	}
}
