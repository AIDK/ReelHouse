namespace Reelhouse.Application.Libraries;

public sealed record LibraryOperationResult(bool Succeeded, IReadOnlyList<string> Errors)
{
    public static LibraryOperationResult Ok() => new(true, Array.Empty<string>());

    public static LibraryOperationResult Fail(IReadOnlyList<string> errors) => new(false, errors);
}
