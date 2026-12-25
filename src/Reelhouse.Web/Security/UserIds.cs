using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;

namespace Reelhouse.Web.Security;

/// <summary>Reads the signed-in account's id from the circuit's own authentication state, never from the browser.</summary>
public static class UserIds
{
    public static async Task<string?> FromAsync(Task<AuthenticationState>? state)
    {
        if (state is null)
        {
            return null;
        }

        var user = (await state).User;
        return user.Identity?.IsAuthenticated == true ? user.FindFirstValue(ClaimTypes.NameIdentifier) : null;
    }
}
