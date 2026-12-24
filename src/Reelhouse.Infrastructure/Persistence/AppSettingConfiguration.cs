using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Reelhouse.Domain.Settings;

namespace Reelhouse.Infrastructure.Persistence;

internal sealed class AppSettingConfiguration : IEntityTypeConfiguration<AppSetting>
{
    public void Configure(EntityTypeBuilder<AppSetting> builder)
    {
        builder.ToTable("AppSettings");

        builder.HasKey(s => s.Key);

        builder.Property(s => s.Key)
            .HasMaxLength(AppSetting.MaxKeyLength)
            .IsRequired();

        builder.Property(s => s.Value)
            .HasMaxLength(AppSetting.MaxValueLength)
            .IsRequired();

        builder.Property(s => s.UpdatedUtc)
            .IsRequired();
    }
}
