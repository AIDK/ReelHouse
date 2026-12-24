namespace Reelhouse.Application.Libraries;

public sealed record PathValidationResult(bool IsValid, string? NormalizedPath, IReadOnlyList<string> Errors)
{
    public static PathValidationResult Ok(string normalizedPath) =>
        new(true, normalizedPath, Array.Empty<string>());

    public static PathValidationResult Fail(string error) =>
        new(false, null, new[] { error });
}
