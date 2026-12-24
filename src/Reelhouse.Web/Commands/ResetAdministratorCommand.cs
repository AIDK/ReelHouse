using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Reelhouse.Application.Security;

namespace Reelhouse.Web.Commands;

/// <summary>
/// Local-only recovery: <c>dotnet run --project src\Reelhouse.Web -- reset-admin</c>.
/// Runs in the console on this PC and exits. It never starts the web server.
/// </summary>
internal static class ResetAdministratorCommand
{
    public static async Task<int> RunAsync(IServiceProvider services)
    {
        Console.WriteLine("Reset administrator password (local recovery).");
        Console.Write("Administrator user name: ");
        var userName = Console.ReadLine() ?? string.Empty;

        var password = ReadSecret("New password: ");
        var confirm = ReadSecret("Confirm new password: ");

        if (!string.Equals(password, confirm, StringComparison.Ordinal))
        {
            Console.Error.WriteLine("The passwords do not match. Nothing was changed.");
            return 1;
        }

        var recovery = services.GetRequiredService<IAdministratorRecovery>();
        var result = await recovery.ResetAdministratorPasswordAsync(userName, password, CancellationToken.None);

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                Console.Error.WriteLine(error);
            }

            return 1;
        }

        Console.WriteLine("Password changed. Sign in with the new password.");
        return 0;
    }

    private static string ReadSecret(string prompt)
    {
        Console.Write(prompt);
        var builder = new StringBuilder();

        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                break;
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (builder.Length > 0)
                {
                    builder.Length--;
                }
            }
            else if (!char.IsControl(key.KeyChar))
            {
                builder.Append(key.KeyChar);
            }
        }

        Console.WriteLine();
        return builder.ToString();
    }
}
