using System.Text.Json;
using System.Text.Json.Nodes;
using MyInvenTree.Core.Contracts;
using MyInvenTree.Core.Security;

namespace MyInvenTree.Api.Compatibility;

/// <summary>Selected Part collection form descriptors, independent of test fixtures.
/// Metadata is a form schema, not a promise that the corresponding write is implemented.</summary>
internal sealed class PartCollectionMetadataProvider(ICurrentActor actor, IPermissionEvaluator permissions)
    : IOptionsMetadataProvider
{
    public async Task<JsonObject> GetOptionsAsync(OptionsMetadataContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (context.Endpoint != OptionsEndpoint.PartCollection || context.ResourceId is not null)
            throw new ArgumentException("Unsupported metadata endpoint or resource.");
        var permission = context.Action switch
        {
            OptionsAction.Get => "view",
            OptionsAction.Post => "add",
            OptionsAction.Put => "change",
            _ => throw new ArgumentException("Unsupported metadata action.")
        };
        if (context.FormValues is { ValueKind: not JsonValueKind.Object })
            throw new ArgumentException("Expected a JSON object.");
        if (!actor.IsAuthenticated || string.IsNullOrEmpty(actor.SubjectId) ||
            !await permissions.IsGrantedAsync("part", "view", null, cancellationToken) ||
            !await permissions.IsGrantedAsync("part", permission, null, cancellationToken))
            throw new UnauthorizedAccessException();
        // Part collection descriptors do not depend on supplied values. Unknown
        // fields are ignored, including purported actor/action/resource overrides.
        return BuildFields();
    }

    private static JsonObject Field(string type, string label, bool required = false,
        bool readOnly = false, bool nullable = false, string? help = null)
    {
        var field = new JsonObject
        {
            ["type"] = type, ["label"] = label, ["required"] = required,
            ["read_only"] = readOnly, ["allow_null"] = nullable
        };
        if (help is not null) field["help_text"] = help;
        return field;
    }

    private static JsonObject Text(string label, string help, int length,
        bool required = false, bool blank = true, bool nullable = false,
        string? defaultValue = null, string type = "string")
    {
        var field = Field(type, label, required, nullable: nullable, help: help);
        field["max_length"] = length;
        field["allow_blank"] = blank;
        if (defaultValue is not null) field["default"] = defaultValue;
        return field;
    }

    private static JsonObject Flag(string label, string help, bool defaultValue = false)
    {
        var field = Field("boolean", label, help: help);
        field["default"] = defaultValue;
        return field;
    }

    private static JsonObject Stock(string label, string help)
    {
        var field = Field("float", label, help: help);
        field["default"] = 0;
        return field;
    }

    private static JsonObject BuildFields()
    {
        // Selected scalar fields of pinned Part model/serializer. Related lookups,
        // nested creation payloads and computed fields remain separate work.
        // Construct fresh nodes for each call (JsonNode has a single parent).
        var expiry = Field("integer", "Default Expiry", help: "Expiry time (in days) for stock items of this part");
        expiry["min_value"] = 0;
        expiry["max_value"] = long.MaxValue;
        expiry["default"] = 0;
        return new JsonObject
        {
            ["pk"] = Field("integer", "ID", readOnly: true),
            ["name"] = Text("Name", "Part name", 100, required: true, blank: false),
            ["description"] = Text("Description", "Part description (optional)", 250),
            ["IPN"] = Text("IPN", "Internal Part Number", 100, defaultValue: ""),
            ["revision"] = Text("Revision", "Part revision or version number", 100, nullable: true, defaultValue: ""),
            ["units"] = Text("Units", "Units of measure for this part", 20, nullable: true, defaultValue: ""),
            ["keywords"] = Text("Keywords", "Part keywords to improve visibility in search results", 250, nullable: true),
            ["link"] = Text("Link", "Link to external URL", 2000, nullable: true, type: "url"),
            ["active"] = Flag("Active", "Is this part active?", true),
            ["assembly"] = Flag("Assembly", "Can this part be built from other parts?"),
            ["component"] = Flag("Component", "Can this part be used to build other parts?", true),
            ["purchaseable"] = Flag("Purchaseable", "Can this part be purchased from external suppliers?", true),
            ["salable"] = Flag("Salable", "Can this part be sold to customers?"),
            ["testable"] = Flag("Testable", "Can this part have test results recorded against it?"),
            ["trackable"] = Flag("Trackable", "Does this part have tracking for unique items?"),
            ["virtual"] = Flag("Virtual", "Is this a virtual part, such as a software product or license?"),
            ["consumable"] = Flag("Consumable", "Is this part consumable, such as glue or a fastener?"),
            ["is_template"] = Flag("Is Template", "Is this part a template part?"),
            ["locked"] = Flag("Locked", "Locked parts cannot be edited"),
            ["default_expiry"] = expiry,
            ["minimum_stock"] = Stock("Minimum Stock", "Minimum allowed stock level"),
            ["maximum_stock"] = Stock("Maximum Stock", "Maximum allowed stock level")
        };
    }
}
