namespace Reelhouse.Application.Security;

/// <summary>One account as the Users page shows it. Never carries a password or hash.</summary>
public sealed record UserSummary(string UserName, bool IsAdministrator, bool IsLockedOut);

public sealed record UserOperationResult(bool Succeeded, IReadOnlyList<string> Errors)
{
    public static UserOperationResult Ok() => new(true, Array.Empty<string>());

    public static UserOperationResult Fail(params string[] errors) => new(false, errors);
}

public sealed record ResetLinkResult(bool Succeeded, string? Token, string? Error)
{
    public static ResetLinkResult Ok(string token) => new(true, token, null);

    public static ResetLinkResult Fail(string error) => new(false, null, error);
}

/// <summary>
/// Account management for the Users page and the reset page. There is no email, so an administrator
/// hands a one-time reset token to the person. Administrator accounts are recovered locally with
/// the <c>reset-admin</c> command and never get a reset token.
/// </summary>
public interface IUserAdministration
{
    Task<IReadOnlyList<UserSummary>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Creates an ordinary (non-administrator) account.</summary>
    Task<UserOperationResult> CreateUserAsync(string userName, string password, CancellationToken cancellationToken);

    /// <summary>
    /// Issues a one-time reset token. Any earlier token for the user stops working. The token
    /// expires after one hour and after it has been used once.
    /// </summary>
    Task<ResetLinkResult> IssueResetTokenAsync(string userName, CancellationToken cancellationToken);

    /// <summary>
    /// Sets a new password with a token. Every failure about the token (unknown user, wrong, used or
    /// expired) gives the same message, so the page does not reveal which accounts exist.
    /// </summary>
    Task<UserOperationResult> ResetPasswordAsync(string userName, string token, string newPassword, CancellationToken cancellationToken);
}
