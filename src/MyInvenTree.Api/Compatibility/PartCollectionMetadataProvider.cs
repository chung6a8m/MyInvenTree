using System.Text.Json;
using System.Text.Json.Nodes;
using MyInvenTree.Core.Contracts;
using MyInvenTree.Core.Security;
using MyInvenTree.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace MyInvenTree.Api.Compatibility;

/// <summary>Selected Part collection and detail form descriptors, independent of test fixtures.
/// Metadata is a form schema, not a promise that the corresponding write is implemented.</summary>
internal sealed partial class PartCollectionMetadataProvider(ICurrentActor actor, IPermissionEvaluator permissions, MyInvenTreeDbContext db, LabelMetadataProvider labels)
    : IOptionsMetadataProvider
{
    public async Task<JsonObject> GetOptionsAsync(OptionsMetadataContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (context.Endpoint == OptionsEndpoint.LabelPrintMetadata)
            return await labels.GetOptionsAsync(context, cancellationToken);
        var detail = context.Endpoint == OptionsEndpoint.PartDetail;
        if (context.Endpoint is not (OptionsEndpoint.PartCollection or OptionsEndpoint.PartDetail) ||
            (detail ? context.ResourceId is null or <= 0 : context.ResourceId is not null))
            throw new ArgumentException("Unsupported metadata endpoint or resource.");
        if ((detail && context.Action == OptionsAction.Post) ||
            (!detail && context.Action == OptionsAction.Delete))
            throw new ArgumentException("Unsupported metadata action.");
        var permission = context.Action switch
        {
            OptionsAction.Get => "view",
            OptionsAction.Post => "add",
            OptionsAction.Put => "change",
            OptionsAction.Delete => "delete",
            _ => throw new ArgumentException("Unsupported metadata action.")
        };
        if (context.FormValues is { ValueKind: not JsonValueKind.Object })
            throw new ArgumentException("Expected a JSON object.");
        var resource = context.ResourceId?.ToString(CultureInfo.InvariantCulture);
        if (!actor.IsAuthenticated || string.IsNullOrEmpty(actor.SubjectId) ||
            !await permissions.IsGrantedAsync("part", "view", resource, cancellationToken) ||
            !await permissions.IsGrantedAsync("part", permission, resource, cancellationToken))
            throw new UnauthorizedAccessException();
        // Object lookup only after authorization, never using the request body.
        var exists = detail && await db.CatalogParts.AsNoTracking()
            .AnyAsync(p => p.Id == context.ResourceId, cancellationToken);
        if (detail && context.Action == OptionsAction.Put && !exists)
            throw new KeyNotFoundException();
        if (context.Action == OptionsAction.Delete)
            return new JsonObject();
        return BuildFields(detail, exists ? context.ResourceId : null, context.Action);
    }

    private static JsonObject Field(string type, string? label, bool required = false,
        bool readOnly = false, bool nullable = false, string? help = null)
    {
        var field = new JsonObject
        {
            ["type"] = type, ["required"] = required,
            ["read_only"] = readOnly, ["allow_null"] = nullable
        };
        if (label is not null) field["label"] = label;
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

    private static JsonObject Related(string label, string model, string url, string? help = null,
        bool required = false, bool nullable = true, bool readOnly = false,
        bool filters = true, string pk = "pk")
    {
        var field = Field("related field", label, required, readOnly, nullable, help);
        field["model"] = model;
        field["api_url"] = url;
        field["pk_field"] = pk;
        if (filters) field["filters"] = new JsonObject();
        return field;
    }

    private static JsonObject Nested(string label, JsonObject children, string? help = null,
        bool nullable = false, bool readOnly = false)
    {
        var field = Field("nested object", label, readOnly: readOnly, nullable: nullable, help: help);
        field["children"] = children;
        return field;
    }

    private static JsonObject Tags()
    {
        var result = Field("list", "Tags");
        result["child"] = new JsonObject { ["type"] = "string", ["required"] = true,
            ["read_only"] = false, ["allow_blank"] = false, ["allow_null"] = false };
        return result;
    }

    internal static JsonObject BuildFields(bool detail, long? id, OptionsAction action)
    {
        // Pinned Part model/serializer and selected form field schema.
        // Relation descriptors are not implementations of lookup or write endpoints.
        // Construct fresh nodes for each call (JsonNode has a single parent).
        var expiry = Field("integer", "Default Expiry", help: "Expiry time (in days) for stock items of this part");
        expiry["min_value"] = 0;
        expiry["max_value"] = long.MaxValue;
        expiry["default"] = 0;
        var fields = new JsonObject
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
            ["maximum_stock"] = Stock("Maximum Stock", "Maximum allowed stock level"),
            ["category"] = Related("Category", "partcategory", "/api/part/category/", "Part category"),
            ["default_location"] = Related("Default Location", "stocklocation", "/api/stock/location/",
                "Where is this item normally stored?"),
            ["revision_of"] = Related("Revision Of", "part", "/api/part/", "Is this part a revision of another part?"),
            ["variant_of"] = Related("Variant Of", "part", "/api/part/", "Is this part a variant of another part?"),
            ["responsible"] = Related("Responsible", "owner", "/api/user/owner/", filters: false),
            ["starred"] = Field("field", "Starred", readOnly: true),
            ["full_name"] = Field("field", "Full name", readOnly: true),
            ["creation_date"] = Field("date", "Creation Date", readOnly: true, nullable: true),
            ["tags"] = Tags()
        };
        fields["variant_of"]!["filters"] = new JsonObject { ["is_template"] = true };
        if (id.HasValue)
            fields["variant_of"]!["instance_filters"] = new JsonObject { ["exclude_tree"] = id.Value };
        fields["default_location_detail"] = Nested("Default location detail", new JsonObject
        {
            ["pk"] = Field("integer", "ID", readOnly: true),
            ["name"] = Text("Name", "Name", 100, required: true, blank: false),
            ["pathstring"] = Text("Path", "Path", 250)
        }, nullable: true, readOnly: true);
        if (action == OptionsAction.Get)
        {
            fields["tags"]!.AsObject().Remove("label");
            fields["default_location_detail"]!.AsObject().Remove("label");
        }
        if (!detail)
        {
            fields["copy_category_parameters"] = Flag("Copy Category Parameters",
                "Copy parameter templates from selected part category", true);
            fields["duplicate"] = Nested("Duplicate Part", new JsonObject
            {
                ["original"] = Related("Original", "part", "/api/part/", "Select instance to duplicate",
                    required: true, nullable: false, filters: false),
                ["copy_image"] = Flag("Copy Image", "Copy image from original part"),
                ["copy_bom"] = Flag("Copy BOM", "Copy bill of materials from original part"),
                ["copy_notes"] = Flag("Copy Notes", "Copy notes from original part", true),
                ["copy_tests"] = Flag("Copy Tests", "Copy test templates from original part"),
                ["copy_parameters"] = Flag("Copy Parameters", "Copy parameters from the original item", true)
            }, "Copy initial data from another Part");
            var quantity = Field("decimal", "Initial Stock Quantity", required: true,
                help: "Specify initial stock quantity for this Part. If quantity is zero, no stock is added.");
            quantity["max_digits"] = 15;
            quantity["decimal_places"] = 5;
            fields["initial_stock"] = Nested("Initial Stock", new JsonObject
            {
                ["quantity"] = quantity,
                ["location"] = Related("Initial Stock Location", "stocklocation", "/api/stock/location/",
                    "Specify initial stock location for this Part", filters: false)
            }, "Create Part with initial stock quantity");
            fields["initial_supplier"] = Nested("Supplier Information", new JsonObject
            {
                ["supplier"] = Related("Supplier", "company", "/api/company/",
                    "Select supplier (or leave blank to skip)", filters: false),
                ["sku"] = Text("SKU", "Supplier stock keeping unit", 100),
                ["manufacturer"] = Related("Manufacturer", "company", "/api/company/",
                    "Select manufacturer (or leave blank to skip)", filters: false),
                ["mpn"] = Text("MPN", "Manufacturer part number", 100)
            }, "Add initial supplier information for this part");
        }
        AddAdditionalFields(fields, action);
        return fields;
    }
}
