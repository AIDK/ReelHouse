using Microsoft.Extensions.Options;
using Reelhouse.Application.Configuration;
using Reelhouse.Domain.Libraries;

namespace Reelhouse.Application.Libraries;

/// <summary>
/// Use cases for media folders. This service has no file operations: adding or removing a
/// library never reads media content or changes files on disk.
/// </summary>
public sealed class LibraryService(
    ILibraryRepository repository,
    LibraryPathValidator validator,
    IOptions<ReelhouseOptions> options,
    TimeProvider timeProvider)
{
    private static readonly string[] NameRequired = ["Enter a name for the library."];

    public Task<IReadOnlyList<MediaLibrary>> ListAsync(CancellationToken cancellationToken) =>
        repository.ListAsync(cancellationToken);

    public async Task<LibraryOperationResult> AddAsync(string? name, LibraryKind kind, string? rawPath, CancellationToken cancellationToken)
    {
        var trimmedName = name?.Trim() ?? string.Empty;
        if (trimmedName.Length == 0)
        {
            return LibraryOperationResult.Fail(NameRequired);
        }

        if (trimmedName.Length > MediaLibrary.MaxNameLength)
        {
            return LibraryOperationResult.Fail(new[] { $"The name can be at most {MediaLibrary.MaxNameLength} characters." });
        }

        var existing = await repository.ListAsync(cancellationToken);
        var validation = validator.ValidateNewRoot(
            rawPath,
            existing.Select(library => library.RootPath),
            options.Value.ResolveDataFolder());

        if (!validation.IsValid)
        {
            return LibraryOperationResult.Fail(validation.Errors);
        }

        var library = MediaLibrary.Create(
            Guid.NewGuid(),
            trimmedName,
            kind,
            validation.NormalizedPath!,
            timeProvider.GetUtcNow().UtcDateTime);

        await repository.AddAsync(library, cancellationToken);
        return LibraryOperationResult.Ok();
    }

    public Task<bool> RemoveAsync(Guid id, CancellationToken cancellationToken) =>
        repository.RemoveAsync(id, cancellationToken);
}
