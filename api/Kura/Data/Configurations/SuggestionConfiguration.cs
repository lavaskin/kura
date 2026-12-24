using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class SuggestionConfiguration : IEntityTypeConfiguration<Suggestion>
{
	public void Configure(EntityTypeBuilder<Suggestion> suggestion)
	{
		suggestion.ToTable("suggestion");
		suggestion.HasKey(s => new { s.ImageId, s.SuggestedTagId });

		suggestion.HasOne(s => s.Image)
			.WithMany(i => i.Suggestions)
			.HasForeignKey(s => s.ImageId)
			.OnDelete(DeleteBehavior.Cascade);
		suggestion.HasOne(s => s.SuggestedTag)
			.WithMany()
			.HasForeignKey(s => s.SuggestedTagId)
			.OnDelete(DeleteBehavior.Cascade);

		suggestion.HasIndex(s => s.SuggestedTagId);
	}
}
