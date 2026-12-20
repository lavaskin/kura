using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class TidyMoveConfiguration : IEntityTypeConfiguration<TidyMove>
{
	public void Configure(EntityTypeBuilder<TidyMove> move)
	{
		move.ToTable("tidy_move");
		move.HasKey(m => m.TidyMoveId);

		move.HasOne(m => m.File)
			.WithMany()
			.HasForeignKey(m => m.FileId)
			.OnDelete(DeleteBehavior.Cascade);

		move.HasIndex(m => m.FileId);
	}
}
