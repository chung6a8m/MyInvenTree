using System.Globalization;
using Microsoft.EntityFrameworkCore;
using MyInvenTree.Infrastructure.Persistence;
using MyInvenTree.Infrastructure.Security;

namespace MyInvenTree.Api.Security;

/// <summary>Local process administration only; never exposed as an HTTP endpoint.</summary>
internal static class SourcingGrantCommand
{
    public static async Task<int> RunAsync(IServiceProvider services, string[] args)
    {
        if (args.Length != 6 ||
            !long.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var recipient) ||
            recipient <= 0 || args[2] is not ("manufacturerpart" or "supplierpart") ||
            args[3] is not ("view" or "add" or "change" or "delete") ||
            args[5] is not ("grant" or "revoke"))
        {
            Console.Error.WriteLine("Usage: sourcing-grant <operator-username> <recipient-account-id> <manufacturerpart|supplierpart> <view|add|change|delete> <collection|object-id> <grant|revoke>");
            return 2;
        }
        long? resourceId = null;
        if (args[4] != "collection")
        {
            if (!long.TryParse(args[4], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
                return 2;
            resourceId = id;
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
            var changed = await scope.ServiceProvider.GetRequiredService<SourcingGrantManager>()
                .SetAsync(account!.Id, recipient, args[2], args[3], resourceId, args[5] == "grant", CancellationToken.None);
            Console.WriteLine(changed ? "Sourcing grant change committed and audited." : "No change required.");
            return 0;
        }
        catch (Exception error) when (error is ArgumentException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("Invalid or unauthorized sourcing grant request.");
            return 1;
        }
    }
}
