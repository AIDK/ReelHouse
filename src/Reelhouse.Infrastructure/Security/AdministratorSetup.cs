using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Reelhouse.Application.Security;
using Reelhouse.Domain.Settings;
using Reelhouse.Infrastructure.Persistence;

namespace Reelhouse.Infrastructure.Security;

/// <summary>
/// One-time administrator creation. A setting row is inserted first; its primary key makes it
/// impossible for two setups to both succeed, even when they run at the same time.
/// </summary>
internal sealed class AdministratorSetup(
    ReelhouseDbContext db,
    UserManager<IdentityUser> users,
    RoleManager<IdentityRole> roles,
    TimeProvider timeProvider) : IAdministratorSetup
{
    internal const string CompletedSettingKey = "setup.administratorCreated";

    public async Task<bool> IsSetupRequiredAsync(CancellationToken cancellationToken) =>
        !await db.AppSettings.AnyAsync(s => s.Key == CompletedSettingKey, cancellationToken);

    public async Task<AdministratorSetupResult> CreateFirstAdministratorAsync(string userName, string password, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            db.AppSettings.Add(AppSetting.Create(CompletedSettingKey, "true", timeProvider.GetUtcNow().UtcDateTime));
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(cancellationToken);
            return AdministratorSetupResult.AlreadyCompleted();
        }
        catch (SqliteException)
        {
            await transaction.RollbackAsync(cancellationToken);
            return AdministratorSetupResult.Busy();
        }

        var user = new IdentityUser { UserName = userName.Trim() };

        var created = await users.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            await transaction.RollbackAsync(cancellationToken);
            return AdministratorSetupResult.Invalid(created.Errors.Select(e => e.Description).ToArray());
        }

        if (!await roles.RoleExistsAsync(Application.Security.Roles.Administrator))
        {
            var role = await roles.CreateAsync(new IdentityRole(Application.Security.Roles.Administrator));
            if (!role.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return AdministratorSetupResult.Invalid(role.Errors.Select(e => e.Description).ToArray());
            }
        }

        var added = await users.AddToRoleAsync(user, Application.Security.Roles.Administrator);
        if (!added.Succeeded)
        {
            await transaction.RollbackAsync(cancellationToken);
            return AdministratorSetupResult.Invalid(added.Errors.Select(e => e.Description).ToArray());
        }

        await transaction.CommitAsync(cancellationToken);
        return AdministratorSetupResult.Created(user.UserName!);
    }
}
