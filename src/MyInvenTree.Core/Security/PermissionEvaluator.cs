namespace MyInvenTree.Core.Security;

/// <summary>A trusted grant from the server-side permission store, never from client input.</summary>
public sealed record PermissionGrant(string Resource, string Action, string? ResourceId);

public interface IPermissionGrantSource
{
    ValueTask<IReadOnlyCollection<PermissionGrant>> GetGrantsAsync(string subjectId, CancellationToken ct);
}

/// <summary>
/// Exact grants only: a collection grant is not a wildcard for objects.
/// Unsupported actions and unauthenticated/unknown actors fail closed.
/// </summary>
public sealed class PermissionEvaluator(ICurrentActor actor, IPermissionGrantSource grants) : IPermissionEvaluator
{
    public async ValueTask<bool> IsGrantedAsync(string resource, string action, string? resourceId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var subject = actor.SubjectId;
        if (!actor.IsAuthenticated || string.IsNullOrWhiteSpace(subject) ||
            string.IsNullOrWhiteSpace(resource) || resource == "*" ||
            (resourceId is not null && (string.IsNullOrWhiteSpace(resourceId) || resourceId == "*")) ||
            action is not ("view" or "add" or "change" or "delete"))
            return false;

        var known = await grants.GetGrantsAsync(subject, ct);
        return known.Any(grant =>
            string.Equals(grant.Resource, resource, StringComparison.Ordinal) &&
            string.Equals(grant.Action, action, StringComparison.Ordinal) &&
            string.Equals(grant.ResourceId, resourceId, StringComparison.Ordinal));
    }
}
