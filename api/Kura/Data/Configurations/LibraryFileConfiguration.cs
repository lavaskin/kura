using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class LibraryFileConfiguration : IEntityTypeConfiguration<LibraryFile>
{
	public void Configure(EntityTypeBuilder<LibraryFile> file)
	{
		file.ToTable("file");
		file.HasKey(f => f.FileId);

		file.HasOne(f => f.Image)
			.WithMany(i => i.Files)
			.HasForeignKey(f => f.ImageId)
			.OnDelete(DeleteBehavior.Restrict);

		file.HasIndex(f => f.Path).IsUnique();
		file.HasIndex(f => new { f.ImageId, f.Missing });
	}
}
