using Microsoft.AspNetCore.Identity;
using Reelhouse.Application.Security;

namespace Reelhouse.Infrastructure.Security;

internal sealed class UserAdministration(UserManager<IdentityUser> users) : IUserAdministration
{
    internal const string InvalidLinkMessage = "This reset link is not valid or has expired. Ask an administrator for a new one.";

    public async Task<IReadOnlyList<UserSummary>> ListAsync(CancellationToken cancellationToken)
    {
        var all = users.Users.OrderBy(u => u.UserName).ToList();
        var now = DateTimeOffset.UtcNow;
        var result = new List<UserSummary>(all.Count);

        foreach (var user in all)
        {
            var isAdmin = await users.IsInRoleAsync(user, Application.Security.Roles.Administrator);
            result.Add(new UserSummary(user.UserName ?? string.Empty, isAdmin, user.LockoutEnd is { } end && end > now));
        }

        return result;
    }

    public async Task<UserOperationResult> CreateUserAsync(string userName, string password, CancellationToken cancellationToken)
    {
        var name = userName.Trim();
        if (name.Length == 0)
        {
            return UserOperationResult.Fail("Enter a user name.");
        }

        var created = await users.CreateAsync(new IdentityUser { UserName = name }, password);
        return created.Succeeded
            ? UserOperationResult.Ok()
            : UserOperationResult.Fail(created.Errors.Select(e => e.Description).ToArray());
    }

    public async Task<ResetLinkResult> IssueResetTokenAsync(string userName, CancellationToken cancellationToken)
    {
        var user = await users.FindByNameAsync(userName.Trim());
        if (user is null)
        {
            return ResetLinkResult.Fail("No user has that name.");
        }

        if (await users.IsInRoleAsync(user, Application.Security.Roles.Administrator))
        {
            return ResetLinkResult.Fail("Administrator passwords are reset on the PC with the reset-admin command.");
        }

        // Changing the security stamp retires every earlier token and signs the person out of old sessions.
        await users.UpdateSecurityStampAsync(user);
        return ResetLinkResult.Ok(await users.GeneratePasswordResetTokenAsync(user));
    }

    public async Task<UserOperationResult> ResetPasswordAsync(string userName, string token, string newPassword, CancellationToken cancellationToken)
    {
        var user = await users.FindByNameAsync(userName.Trim());
        if (user is null || string.IsNullOrWhiteSpace(token) || await users.IsInRoleAsync(user, Application.Security.Roles.Administrator))
        {
            return UserOperationResult.Fail(InvalidLinkMessage);
        }

        // A rejected (weak) password leaves the token unused; only a bad token reports as an invalid link.
        var reset = await users.ResetPasswordAsync(user, token, newPassword);
        if (!reset.Succeeded)
        {
            return reset.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken))
                ? UserOperationResult.Fail(InvalidLinkMessage)
                : UserOperationResult.Fail(reset.Errors.Select(e => e.Description).ToArray());
        }

        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        return UserOperationResult.Ok();
    }
}
