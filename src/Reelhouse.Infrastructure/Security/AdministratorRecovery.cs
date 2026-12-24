using Microsoft.AspNetCore.Identity;
using Reelhouse.Application.Security;

namespace Reelhouse.Infrastructure.Security;

internal sealed class AdministratorRecovery(UserManager<IdentityUser> users) : IAdministratorRecovery
{
    public async Task<AdministratorRecoveryResult> ResetAdministratorPasswordAsync(string userName, string newPassword, CancellationToken cancellationToken)
    {
        var user = await users.FindByNameAsync(userName.Trim());
        if (user is null || !await users.IsInRoleAsync(user, Application.Security.Roles.Administrator))
        {
            return AdministratorRecoveryResult.Fail("No administrator has that user name.");
        }

        var token = await users.GeneratePasswordResetTokenAsync(user);
        var reset = await users.ResetPasswordAsync(user, token, newPassword);
        if (!reset.Succeeded)
        {
            return AdministratorRecoveryResult.Fail(reset.Errors.Select(e => e.Description).ToArray());
        }

        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        return AdministratorRecoveryResult.Ok();
    }
}
