using System.Security.Claims;
using MyInvenTree.Core.Security;

namespace MyInvenTree.Api.Security;

/// <summary>Reads only the authenticated server-side principal.</summary>
public sealed class CurrentActor(IHttpContextAccessor contextAccessor) : ICurrentActor
{
    public string? SubjectId
    {
        get
        {
            var identities = contextAccessor.HttpContext?.User.Identities
                .Where(identity => identity.IsAuthenticated).ToArray();
            // Ambiguous identities cannot supply an actor for business authorization.
            if (identities is not { Length: 1 })
                return null;
            var subjects = identities[0].FindAll(ClaimTypes.NameIdentifier).ToArray();
            return subjects is { Length: 1 } && !string.IsNullOrWhiteSpace(subjects[0].Value)
                ? subjects[0].Value : null;
        }
    }

    public bool IsAuthenticated => SubjectId is not null;
}
