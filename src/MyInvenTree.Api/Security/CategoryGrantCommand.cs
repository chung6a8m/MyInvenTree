using System.Globalization;
using Microsoft.EntityFrameworkCore;
using MyInvenTree.Infrastructure.Persistence;
using MyInvenTree.Infrastructure.Security;

namespace MyInvenTree.Api.Security;

/// <summary>Local process administration only: requires trusted OS/database access
/// plus the operator's existing application password. No web entry point.</summary>
internal static class CategoryGrantCommand
{
    public static async Task<int> RunAsync(IServiceProvider services, string[] args, bool part = false, bool parameter = false)
    {
        string? resource = null;
        if (parameter)
        {
            if (args.Length != 6 || !ParameterGrantManager.IsSupported(args[2]))
            {
                Console.Error.WriteLine("Usage: parameter-grant <operator-username> <recipient-account-id> <parametertemplate|partcategoryparametertemplate|parameter> <view|add|change|delete> <collection|id> <grant|revoke>");
                return 2;
            }
            resource = args[2];
            args = [args[0], args[1], args[3], args[4], args[5]];
        }
        // All identifiers and action are explicit; never accept arbitrary resources
        // or wildcard object identifiers. The password is not a command-line argument.
        if (args.Length != 5 || !long.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var recipient)
            || recipient <= 0 || args[4] is not ("grant" or "revoke"))
        {
            Console.Error.WriteLine(part
                ? "Usage: part-grant <operator-username> <recipient-account-id> <view|add|change|delete> <collection|part-id> <grant|revoke>"
                : "Usage: category-grant <operator-username> <recipient-account-id> <view|add|change|delete> <collection|category-id> <grant|revoke>");
            return 2;
        }
        long? category = null;
        if (args[3] != "collection")
        {
            if (!long.TryParse(args[3], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                return 2;
            category = id;
        }
        if (Console.IsInputRedirected)
        {
            Console.Error.WriteLine("Run from a trusted interactive terminal; password input is not echoed.");
            return 2;
        }
        Console.Error.Write("Operator password: ");
        var chars = new List<char>();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.Backspace)
            {
                if (chars.Count > 0) chars.RemoveAt(chars.Count - 1);
            }
            else if (!char.IsControl(key.KeyChar) && chars.Count < 1024) chars.Add(key.KeyChar);
        }
        Console.Error.WriteLine();
        var password = new string(chars.ToArray());
        chars.Clear();
        try
        {
            await using var scope = services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<MyInvenTreeDbContext>();
            var normalized = args[0].Trim().ToUpperInvariant();
            var account = await db.AuthUsers.AsNoTracking().SingleOrDefaultAsync(x => x.NormalizedUsername == normalized);
            if (!scope.ServiceProvider.GetRequiredService<PasswordVerifier>().IsValid(account, password))
            {
                Console.Error.WriteLine("Operator authentication failed.");
                return 1;
            }
            var changed = parameter
                ? await scope.ServiceProvider.GetRequiredService<ParameterGrantManager>()
                    .SetAsync(account!.Id, recipient, resource!, args[2], category, args[4] == "grant", CancellationToken.None)
                : part
                ? await scope.ServiceProvider.GetRequiredService<PartGrantManager>()
                    .SetAsync(account!.Id, recipient, args[2], category, args[4] == "grant", CancellationToken.None)
                : await scope.ServiceProvider.GetRequiredService<CategoryGrantManager>()
                    .SetAsync(account!.Id, recipient, args[2], category, args[4] == "grant", CancellationToken.None);
            Console.WriteLine(changed ? "Grant change committed and audited." : "No change required.");
            return 0;
        }
        catch (Exception error) when (error is ArgumentException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("Invalid or unauthorized grant request.");
            return 1;
        }
    }
}
