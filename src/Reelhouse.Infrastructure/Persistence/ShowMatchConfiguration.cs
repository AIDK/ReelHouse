using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Reelhouse.Domain.Metadata;

namespace Reelhouse.Infrastructure.Persistence;

internal sealed class ShowMatchConfiguration : IEntityTypeConfiguration<ShowMatch>
{
    public void Configure(EntityTypeBuilder<ShowMatch> builder)
    {
        builder.ToTable("ShowMatches");

        builder.HasKey(m => m.Id);

        builder.Property(m => m.LibraryId).IsRequired();
        builder.Property(m => m.ShowKey).HasMaxLength(ShowMatch.MaxKeyLength).IsRequired();
        builder.HasIndex(m => new { m.LibraryId, m.ShowKey }).IsUnique();

        builder.Property(m => m.Provider).HasMaxLength(ShowMatch.MaxProviderLength).IsRequired();
        builder.Property(m => m.ProviderId).HasMaxLength(ShowMatch.MaxProviderIdLength).IsRequired();
        builder.Property(m => m.Title).HasMaxLength(ShowMatch.MaxTitleLength).IsRequired();
        builder.Property(m => m.Overview).HasMaxLength(ShowMatch.MaxOverviewLength);
        builder.Property(m => m.Hidden).IsRequired();
        builder.Property(m => m.Genres).HasMaxLength(GenreList.MaxStoredLength);
        builder.Property(m => m.VoteAverage);
        builder.Property(m => m.Status);
        builder.Property(m => m.ConfirmedUtc).IsRequired();
        builder.Property(m => m.RefreshedUtc).IsRequired();
    }
}
