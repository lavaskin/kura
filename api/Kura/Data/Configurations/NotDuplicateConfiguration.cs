using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class NotDuplicateConfiguration : IEntityTypeConfiguration<NotDuplicate>
{
	public void Configure(EntityTypeBuilder<NotDuplicate> pair)
	{
		pair.ToTable("not_duplicate");
		pair.HasKey(p => new { p.Sha256, p.OtherSha256 });

		pair.Property(p => p.Sha256).HasMaxLength(64);
		pair.Property(p => p.OtherSha256).HasMaxLength(64);
	}
}
