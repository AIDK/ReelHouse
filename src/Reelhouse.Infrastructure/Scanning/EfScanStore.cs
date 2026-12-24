using Microsoft.EntityFrameworkCore;
using Reelhouse.Application.Scanning;
using Reelhouse.Domain.Scanning;
using Reelhouse.Infrastructure.Persistence;

namespace Reelhouse.Infrastructure.Scanning;

internal sealed class EfScanStore(ReelhouseDbContext db) : IScanStore
{
    private const int MissingBatchSize = 500;

    public Task<ScanJob?> FindJobAsync(Guid jobId, CancellationToken cancellationToken) =>
        db.ScanJobs.FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken);

    public async Task<IReadOnlyList<ScanJob>> FindUnfinishedJobsAsync(CancellationToken cancellationToken) =>
        await db.ScanJobs
            .Where(j => j.Status == ScanStatus.Queued || j.Status == ScanStatus.Running)
            .ToListAsync(cancellationToken);

    public async Task SaveJobAsync(ScanJob job, CancellationToken cancellationToken)
    {
        if (db.Entry(job).State == EntityState.Detached)
        {
            db.ScanJobs.Add(job);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<Dictionary<string, FileSnapshot>> LoadFileIndexAsync(Guid libraryId, CancellationToken cancellationToken)
    {
        var rows = await db.MediaFiles
            .AsNoTracking()
            .Where(f => f.LibraryId == libraryId)
            .Select(f => new { f.Id, f.Path, f.SizeBytes, f.LastWriteUtc, f.Status, f.ProbeStatus, f.AudioStreamCount, f.AudioCodec })
            .ToListAsync(cancellationToken);

        var index = new Dictionary<string, FileSnapshot>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            index[row.Path] = new FileSnapshot(row.Id, row.SizeBytes, row.LastWriteUtc, row.Status, row.ProbeStatus,
                row.ProbeStatus == ProbeStatus.Probed && row.AudioStreamCount > 0 && row.AudioCodec == null);
        }

        return index;
    }

    public Task<MediaFile?> FindFileAsync(Guid fileId, CancellationToken cancellationToken) =>
        db.MediaFiles.FirstOrDefaultAsync(f => f.Id == fileId, cancellationToken);

    public async Task SaveFilesAsync(IReadOnlyList<MediaFile> files, CancellationToken cancellationToken)
    {
        foreach (var file in files)
        {
            if (db.Entry(file).State == EntityState.Detached)
            {
                db.MediaFiles.Add(file);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<int> MarkMissingAsync(Guid libraryId, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        var all = paths.ToArray();
        var marked = 0;

        for (var offset = 0; offset < all.Length; offset += MissingBatchSize)
        {
            var batch = all.Skip(offset).Take(MissingBatchSize).ToArray();
            var targets = await db.MediaFiles
                .Where(f => f.LibraryId == libraryId && f.Status == FileStatus.Present && batch.Contains(f.Path))
                .ToListAsync(cancellationToken);

            foreach (var file in targets)
            {
                file.MarkMissing();
            }

            marked += targets.Count;
        }

        await db.SaveChangesAsync(cancellationToken);
        return marked;
    }
}
