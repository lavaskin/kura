using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class ImportChoiceConfiguration : IEntityTypeConfiguration<ImportChoice>
{
	public void Configure(EntityTypeBuilder<ImportChoice> choice)
	{
		choice.ToTable("import_choice");
		choice.HasKey(c => c.ImportChoiceId);

		choice.HasIndex(c => new { c.Kind, c.Key }).IsUnique();
	}
}
