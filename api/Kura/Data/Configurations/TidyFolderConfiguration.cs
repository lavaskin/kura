using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Kura.Data.Configurations;

public sealed class TidyFolderConfiguration : IEntityTypeConfiguration<TidyFolder>
{
	public void Configure(EntityTypeBuilder<TidyFolder> folder)
	{
		folder.ToTable("tidy_folder");
		folder.HasKey(f => f.Path);
	}
}
