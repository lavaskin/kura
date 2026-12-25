using Kura.Libraries;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class AddedFileConfiguration : IEntityTypeConfiguration<AddedFile>
{
	public void Configure(EntityTypeBuilder<AddedFile> added)
	{
		added.ToTable("added_file");
		added.HasKey(f => f.Sha256);

		added.Property(f => f.Sha256).HasMaxLength(64);
		added.Property(f => f.Source).HasMaxLength(ImageSource.Longest);
		added.HasOne(f => f.Addition)
			.WithMany()
			.HasForeignKey(f => f.AdditionId)
			.OnDelete(DeleteBehavior.Cascade);

		added.HasIndex(f => f.AdditionId);
		added.HasIndex(f => f.Path);
	}
}
