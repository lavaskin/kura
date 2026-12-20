using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class TriagePresetConfiguration : IEntityTypeConfiguration<TriagePreset>
{
	public void Configure(EntityTypeBuilder<TriagePreset> preset)
	{
		preset.ToTable("triage_preset");
		preset.HasKey(p => p.Key);
		preset.Property(p => p.Key).ValueGeneratedNever();

		preset.HasOne(p => p.Tag)
			.WithMany()
			.HasForeignKey(p => p.TagId)
			.OnDelete(DeleteBehavior.Cascade);

		preset.HasIndex(p => p.TagId).IsUnique();
	}
}
