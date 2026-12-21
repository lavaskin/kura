using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class LibrarySettingsConfiguration : IEntityTypeConfiguration<LibrarySettings>
{
	public void Configure(EntityTypeBuilder<LibrarySettings> settings)
	{
		settings.ToTable("library_settings");
		settings.HasKey(s => s.LibrarySettingsId);
		settings.Property(s => s.LibrarySettingsId).ValueGeneratedNever();

		settings.HasOne(s => s.DefaultCategory)
			.WithMany()
			.HasForeignKey(s => s.DefaultCategoryId)
			.OnDelete(DeleteBehavior.Restrict);

		settings.HasOne(s => s.FallbackCategory)
			.WithMany()
			.HasForeignKey(s => s.FallbackCategoryId)
			.OnDelete(DeleteBehavior.SetNull);
	}
}
