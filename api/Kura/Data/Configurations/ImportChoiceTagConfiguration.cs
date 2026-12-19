using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class ImportChoiceTagConfiguration : IEntityTypeConfiguration<ImportChoiceTag>
{
	public void Configure(EntityTypeBuilder<ImportChoiceTag> choiceTag)
	{
		choiceTag.ToTable("import_choice_tag");
		choiceTag.HasKey(t => new { t.ImportChoiceId, t.TagId });

		choiceTag.HasOne(t => t.Choice)
			.WithMany(c => c.Tags)
			.HasForeignKey(t => t.ImportChoiceId)
			.OnDelete(DeleteBehavior.Cascade);
		choiceTag.HasOne(t => t.Tag)
			.WithMany()
			.HasForeignKey(t => t.TagId)
			.OnDelete(DeleteBehavior.Cascade);

		choiceTag.HasIndex(t => t.TagId);
	}
}
