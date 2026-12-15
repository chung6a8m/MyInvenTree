using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MyInvenTree.Core.Contracts;
using MyInvenTree.Core.Security;
using MyInvenTree.Infrastructure.Persistence;

namespace MyInvenTree.Api.Compatibility;

internal sealed class MetadataContextException(string field, string message) : Exception(message)
{
    public string Field { get; } = field;
}

/// <summary>Builds representative nested dependent metadata from configured
/// profiles, not fixture responses. Nothing in this provider can print a label.</summary>
internal sealed class LabelMetadataProvider(ICurrentActor actor, IPermissionEvaluator permissions,
    MyInvenTreeDbContext db, IOptions<LabelMetadataSettings> options)
{
    public async Task<JsonObject> GetOptionsAsync(OptionsMetadataContext context, CancellationToken ct)
    {
        if (context.Endpoint != OptionsEndpoint.LabelPrintMetadata || context.Action != OptionsAction.Post ||
            context.ResourceId is not null)
            throw new ArgumentException("Unsupported metadata endpoint, method or resource.");

        if (!actor.IsAuthenticated || string.IsNullOrEmpty(actor.SubjectId) ||
            !await permissions.IsGrantedAsync("label_metadata", "view", null, ct))
            throw new UnauthorizedAccessException();

        if (context.FormValues is not { ValueKind: JsonValueKind.Object } form)
            throw new MetadataContextException("context", "Expected a JSON form object.");
        if (!form.TryGetProperty("plugin", out var plugin) || plugin.ValueKind != JsonValueKind.String ||
            plugin.GetString() != "inventreelabelmachine")
            throw new MetadataContextException("plugin", "Unsupported metadata plugin.");
        if (!form.TryGetProperty("template", out var template) ||
            template.ValueKind != JsonValueKind.Number || !template.TryGetInt64(out var templateId) ||
            !options.Value.TemplateIds.Contains(templateId))
            throw new MetadataContextException("template", "Unknown Part label metadata template.");
        if (!form.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array ||
            items.GetArrayLength() is < 1 or > 128)
            throw new MetadataContextException("items", "Expected one or more Part identifiers.");

        var ids = new HashSet<long>();
        foreach (var item in items.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetInt64(out var id) || id <= 0 || !ids.Add(id))
                throw new MetadataContextException("items", "Invalid or duplicate Part identifier.");
            // Authorize every item before looking up its existence. Never trust
            // the body to identify the actor or grant label/Part permissions.
            if (!await permissions.IsGrantedAsync("part", "view", id.ToString(CultureInfo.InvariantCulture), ct))
                throw new UnauthorizedAccessException();
        }
        if (!long.TryParse(actor.SubjectId, NumberStyles.None, CultureInfo.InvariantCulture, out var actorId))
            throw new UnauthorizedAccessException();
        var access = await CategoryAccess.LoadAsync(db, actorId, ct);
        if (!access.Collection("view", PartAccess.Resource)) throw new UnauthorizedAccessException();
        var categories = await CategorySnapshot.LoadAsync(db, access, ct);
        // A known exact grant is not enough when a linked category is hidden.
        var parts = await db.CatalogParts.AsNoTracking().Where(p => ids.Contains(p.Id)).ToArrayAsync(ct);
        if (parts.Any(p => !PartAccess.LinkedCategoryVisible(p, access, categories)))
            throw new UnauthorizedAccessException();
        var itemCount = parts.Length;
        if (itemCount != ids.Count)
            throw new MetadataContextException("items", "Unknown Part identifier.");

        var profiles = options.Value.Profiles;
        if (profiles.Length == 0)
            throw new MetadataContextException("machine", "No label metadata profiles configured.");
        var selected = profiles[0];
        if (form.TryGetProperty("machine", out var machine) && machine.ValueKind != JsonValueKind.Null)
        {
            if (machine.ValueKind != JsonValueKind.String ||
                !Guid.TryParseExact(machine.GetString(), "D", out var machineId) ||
                profiles.FirstOrDefault(p => p.Id == machineId) is not { } profile)
                throw new MetadataContextException("machine", "Invalid machine choice.");
            selected = profile;
        }
        // Additional unrelated current form values do not affect choices.
        return BuildFields(profiles, selected);
    }

    private static JsonObject Field(string type, string? label = null, bool required = false, string? help = null)
    {
        var result = new JsonObject { ["type"] = type, ["required"] = required,
            ["read_only"] = false, ["allow_null"] = false };
        if (label is not null) result["label"] = label;
        if (help is not null) result["help_text"] = help;
        return result;
    }

    private static JsonObject Related(string label, string help, string model, string url, string pk, bool required)
    {
        var result = Field("related field", label, required, help);
        result["model"] = model;
        result["api_url"] = url;
        result["pk_field"] = pk;
        return result;
    }

    private static JsonObject Choice(string label, bool required, JsonArray choices, string defaultValue, string? help = null)
    {
        var field = Field("choice", label, required, help);
        field["choices"] = choices;
        field["default"] = defaultValue;
        field["allow_blank"] = false;
        return field;
    }

    private static JsonObject ChoiceItem(string value, string displayName) =>
        new() { ["value"] = value, ["display_name"] = displayName };

    private static JsonObject BuildFields(LabelMediaProfile[] profiles, LabelMediaProfile selected)
    {
        var items = Field("list", "Items", required: true, help: "List of item primary keys to include in the report");
        items["child"] = Field("integer", required: true);
        var machineChoices = new JsonArray(profiles.Select(p => (JsonNode)ChoiceItem(p.Id.ToString("D"), p.Name)).ToArray());
        var copies = Field("integer", "Copies", help: "Number of copies to print for each label");
        copies["default"] = 1;
        string Width(int width) => width.ToString(CultureInfo.InvariantCulture);
        var mediaChoices = new JsonArray(selected.MediaWidths
            .Select(w => (JsonNode)ChoiceItem(Width(w), Width(w) + "mm")).ToArray());
        var child = Field("nested object", required: true);
        child["children"] = new JsonObject
        {
            ["copies"] = copies,
            ["label"] = Choice("Label Media", false, mediaChoices, Width(selected.DefaultWidth), "Select label media type")
        };
        var dependent = Field("dependent field", "Options");
        dependent["child"] = child;
        dependent["default"] = new JsonObject();
        dependent["depends_on"] = new JsonArray("machine");

        return new JsonObject
        {
            ["template"] = Related("Template", "Select label template", "labeltemplate", "/api/label/template/", "pk", true),
            ["plugin"] = Related("Printing Plugin", "Select plugin to use for label printing", "pluginconfig", "/api/plugins/", "key", false),
            ["items"] = items,
            ["machine"] = Choice("Machine", true, machineChoices, profiles[0].Id.ToString("D")),
            ["driver_options"] = dependent
        };
    }
}
