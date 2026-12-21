using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class AdditionConfiguration : IEntityTypeConfiguration<Addition>
{
	public void Configure(EntityTypeBuilder<Addition> addition)
	{
		addition.ToTable("addition");
		addition.HasKey(a => a.AdditionId);

		addition.HasIndex(a => a.Folder);
	}
}
