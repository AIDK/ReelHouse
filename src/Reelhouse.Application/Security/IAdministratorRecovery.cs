namespace Reelhouse.Application.Security;

/// <summary>
/// Local recovery for a forgotten administrator password. Only the local
/// <c>reset-admin</c> command uses this; it is not exposed over HTTP.
/// </summary>
public interface IAdministratorRecovery
{
    Task<AdministratorRecoveryResult> ResetAdministratorPasswordAsync(string userName, string newPassword, CancellationToken cancellationToken);
}

public sealed record AdministratorRecoveryResult(bool Succeeded, IReadOnlyList<string> Errors)
{
    public static AdministratorRecoveryResult Ok() => new(true, Array.Empty<string>());

    public static AdministratorRecoveryResult Fail(params string[] errors) => new(false, errors);
}
