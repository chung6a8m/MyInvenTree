namespace MyInvenTree.Core.Security;

public interface IPermissionEvaluator
{
    ValueTask<bool> IsGrantedAsync(string resource, string action, string? resourceId, CancellationToken ct);
}
