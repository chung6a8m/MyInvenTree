using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyInvenTree.Core.Contracts;

// Deliberately closed over the selected P1 surface, not a client-provided
// URL/type/permission name. Unknown enum values must fail closed.
public enum OptionsEndpoint
{
    PartCollection = 1,
    PartDetail = 2,
    LabelPrintMetadata = 3
}

public enum OptionsAction
{
    Get = 1,
    Post = 2,
    Put = 3,
    Delete = 4
}

/// <summary>
/// Server-derived endpoint, target action and optional resource id, plus
/// untrusted form state. Route/object context is never taken from the body.
/// PATCH is normalized to PUT at the HTTP adapter, as in pinned React.
/// </summary>
public sealed record OptionsMetadataContext(
    OptionsEndpoint Endpoint,
    OptionsAction Action,
    long? ResourceId,
    JsonElement? FormValues);

/// <summary>
/// Builds one method's field metadata. An implementation must use the
/// authenticated scoped ICurrentActor and permission evaluator, validate
/// the endpoint/action/object and form values, and fail closed before
/// returning metadata. An empty field object is not authorization to write.
/// The HTTP adapter is responsible for composing the permitted actions and
/// mapping errors. No implementation may replay test fixtures or mutate state.
/// </summary>
public interface IOptionsMetadataProvider
{
    Task<JsonObject> GetOptionsAsync(OptionsMetadataContext context, CancellationToken cancellationToken);
}
