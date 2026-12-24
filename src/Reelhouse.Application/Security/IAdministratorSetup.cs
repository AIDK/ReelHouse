namespace Reelhouse.Application.Security;

public interface IAdministratorSetup
{
    /// <summary>True until the first administrator has been created.</summary>
    Task<bool> IsSetupRequiredAsync(CancellationToken cancellationToken);

    /// <summary>Creates the first administrator. Only one call can ever succeed.</summary>
    Task<AdministratorSetupResult> CreateFirstAdministratorAsync(string userName, string password, CancellationToken cancellationToken);
}

public enum AdministratorSetupStatus
{
    Created,
    AlreadyCompleted,
    Busy,
    Invalid,
}

public sealed record AdministratorSetupResult(AdministratorSetupStatus Status, string? UserName, IReadOnlyList<string> Errors)
{
    public static AdministratorSetupResult Created(string userName) =>
        new(AdministratorSetupStatus.Created, userName, Array.Empty<string>());

    public static AdministratorSetupResult AlreadyCompleted() =>
        new(AdministratorSetupStatus.AlreadyCompleted, null, Array.Empty<string>());

    public static AdministratorSetupResult Busy() =>
        new(AdministratorSetupStatus.Busy, null, Array.Empty<string>());

    public static AdministratorSetupResult Invalid(IReadOnlyList<string> errors) =>
        new(AdministratorSetupStatus.Invalid, null, errors);
}
