using System.Text.Json.Nodes;
using MyInvenTree.Core.Contracts;

namespace MyInvenTree.Api.Compatibility;

// Compatibility-only descriptors for the pinned PartSerializer, category,
// parameter and price-break serializers. These declare wire fields; they
// are not a Catalog/Inventory implementation and never access test fixtures.
internal sealed partial class PartCollectionMetadataProvider
{
    private static JsonObject ReadOnlyString(string label, int? length = null, string? help = null)
    {
        var field = Field("string", label, readOnly: true, help: help);
        field["allow_blank"] = false;
        if (length.HasValue) field["max_length"] = length.Value;
        return field;
    }

    private static JsonObject DecimalField(string label, bool readOnly = false, bool nullable = true,
        string? help = null)
    {
        var field = Field("decimal", label, readOnly: readOnly, nullable: nullable, help: help);
        field["max_digits"] = 19;
        field["decimal_places"] = 6;
        return field;
    }

    private static JsonObject ReadOnlyList(string? label, JsonObject children)
    {
        var field = Field("field", label, readOnly: true, nullable: true);
        var child = Field("nested object", null, readOnly: true, nullable: true);
        child["children"] = children;
        field["child"] = child;
        return field;
    }

    private static JsonObject PathChildren() => new()
    {
        ["pk"] = Field("integer", "Pk", readOnly: true),
        ["name"] = ReadOnlyString("Name")
    };

    private static JsonObject ModelTypeField(bool template)
    {
        // Pinned baseline model-type choices (common.validators + registered
        // parameter mixin models). These are schema vocabulary, not enabled modules.
        (string Value, string Name)[] values =
        [
            ("build.build", "Build Order"), ("company.company", "Company"),
            ("company.manufacturerpart", "Manufacturer Part"), ("company.supplierpart", "Supplier Part"),
            ("order.purchaseorder", "Purchase Order"), ("order.returnorder", "Return Order"),
            ("order.salesorder", "Sales Order"), ("order.salesordershipment", "Sales Order Shipment"),
            ("order.transferorder", "Transfer Order"), ("part.part", "Part"),
            ("part.partcategory", "Part Category"), ("stock.stocklocation", "Stock Location")
        ];
        var choices = new JsonArray();
        if (template) choices.Add(new JsonObject { ["value"] = "", ["display_name"] = "---------" });
        foreach (var (value, name) in values)
            choices.Add(new JsonObject { ["value"] = value, ["display_name"] = name });
        var field = Field("choice", "Model Type", nullable: template,
            help: template ? "Target model type for this parameter template" : null);
        field["choices"] = choices;
        field["default"] = "";
        field["allow_blank"] = false;
        field["filters"] = new JsonObject();
        return field;
    }

    private static JsonObject ParameterTemplateFields()
    {
        var unique = Field("choice", "Uniqueness",
            help: "Enforce uniqueness of linked parameter values against this template");
        unique["choices"] = new JsonArray(
            new JsonObject { ["value"] = 0, ["display_name"] = "No uniqueness required" },
            new JsonObject { ["value"] = 1, ["display_name"] = "Unique for model type" },
            new JsonObject { ["value"] = 2, ["display_name"] = "Globally unique" });
        unique["allow_blank"] = false;
        unique["default"] = 0;
        return new JsonObject
        {
            ["pk"] = Field("integer", "ID", readOnly: true),
            ["name"] = Text("Name", "Parameter Name", 100, required: true, blank: false),
            ["units"] = Text("Units", "Physical units for this parameter", 25),
            ["description"] = Text("Description", "Parameter description", 250),
            ["model_type"] = ModelTypeField(true),
            ["checkbox"] = Flag("Checkbox", "Is this parameter a checkbox?"),
            ["choices"] = Text("Choices", "Valid choices for this parameter (comma-separated)", 5000),
            ["selectionlist"] = Related("Selection List", "selectionlist", "/api/selection/",
                "Selection list for this parameter"),
            ["enabled"] = Flag("Enabled", "Is this parameter template enabled?", true),
            ["unique"] = unique
        };
    }

    private static JsonObject UserFields()
    {
        var username = Text("Username", "Username", 150, required: true, blank: false);
        username["read_only"] = true;
        var email = Text("Email", "Email address of the user", 254, required: true, type: "email");
        email["read_only"] = true;
        return new JsonObject
        {
            ["pk"] = Field("integer", "ID", readOnly: true),
            ["username"] = username,
            ["first_name"] = Text("First Name", "First name of the user", 150, required: true),
            ["last_name"] = Text("Last Name", "Last name of the user", 150, required: true),
            ["email"] = email
        };
    }

    private static JsonObject ParameterFields()
    {
        var modelId = Field("integer", "Model ID", required: true,
            help: "ID of the target model for this parameter");
        modelId["min_value"] = 0;
        modelId["max_value"] = long.MaxValue;
        var data = Text("Data", "Parameter Value", 500, required: true, blank: false);
        data["min_length"] = 1;
        var numeric = Field("float", "Data numeric", nullable: true);
        numeric["default"] = null;
        var updated = Field("datetime", "Updated", readOnly: true, nullable: true, help: "Timestamp of last update");
        updated["default"] = null;
        var updatedBy = Field("field", "Update By", readOnly: true, nullable: true,
            help: "User who last updated this object");
        updatedBy["filters"] = new JsonObject();
        return new JsonObject
        {
            ["pk"] = Field("integer", "ID", readOnly: true),
            ["template"] = Related("Template", "parametertemplate", "/api/parameter/template/",
                "Parameter template", required: true, nullable: false),
            ["model_type"] = ModelTypeField(false),
            ["model_id"] = modelId,
            ["data"] = data,
            ["data_numeric"] = numeric,
            ["note"] = Text("Note", "Optional note field", 500),
            ["updated"] = updated,
            ["updated_by"] = updatedBy,
            ["template_detail"] = Nested("Template detail", ParameterTemplateFields(), readOnly: true),
            ["updated_by_detail"] = Nested("Updated by detail", UserFields(), nullable: true, readOnly: true)
        };
    }

    private static JsonObject CategoryFields()
    {
        var path = Text("Path", "Path", 250, blank: false);
        path["read_only"] = true;
        return new JsonObject
        {
            ["pk"] = Field("integer", "ID", readOnly: true),
            ["name"] = Text("Name", "Name", 100, required: true, blank: false),
            ["description"] = Text("Description", "Description (optional)", 250),
            ["default_location"] = Related("Default Location", "stocklocation", "/api/stock/location/",
                "Default location for parts in this category"),
            ["default_keywords"] = Text("Default keywords", "Default keywords for parts in this category", 250, nullable: true),
            ["level"] = Field("integer", "Level", readOnly: true),
            ["parent"] = Related("Parent Category", "partcategory", "/api/part/category/", "Parent part category"),
            ["part_count"] = Field("integer", "Parts", readOnly: true, nullable: true),
            ["subcategories"] = Field("integer", "Subcategories", readOnly: true, nullable: true),
            ["pathstring"] = path,
            ["starred"] = Field("field", "Starred", readOnly: true),
            ["structural"] = Flag("Structural", "Parts may not be directly assigned to a structural category, but may be assigned to child categories."),
            ["icon"] = Text("Icon", "Icon (optional)", 100, nullable: true),
            ["parent_default_location"] = Field("integer", "Parent default location", readOnly: true, nullable: true),
            ["path"] = ReadOnlyList(null, PathChildren()),
            ["parameters"] = ReadOnlyList(null, ParameterFields())
        };
    }

    private static JsonObject PriceBreakFields()
    {
        // Pinned default currency vocabulary only. No pricing service, exchange
        // rate or transaction capability is implied by the metadata descriptor.
        (string Code, string Name)[] currencies =
        [
            ("AUD", "Australian Dollar"), ("CAD", "Canadian Dollar"), ("CNY", "Chinese Yuan"),
            ("EUR", "Euro"), ("GBP", "British Pound"), ("JPY", "Japanese Yen"),
            ("NZD", "New Zealand Dollar"), ("USD", "US Dollar")
        ];
        var currency = Field("choice", "Currency", help: "Currency for this price break");
        currency["choices"] = new JsonArray(currencies.Select(c => (JsonNode)new JsonObject
            { ["value"] = c.Code, ["display_name"] = c.Code + " - " + c.Name }).ToArray());
        currency["default"] = "USD";
        currency["allow_blank"] = false;
        currency["max_length"] = 3;
        var part = Related("Part", "part", "/api/part/", required: true, nullable: false);
        part["filters"] = new JsonObject { ["salable"] = true };
        var quantity = Field("float", "Quantity", required: true, help: "Price break quantity");
        quantity["default"] = 1;
        return new JsonObject
        {
            ["pk"] = Field("integer", "ID", readOnly: true),
            ["part"] = part,
            ["quantity"] = quantity,
            ["price"] = DecimalField("Price", help: "Unit price at specified quantity"),
            ["price_currency"] = currency
        };
    }

    private static void AddAdditionalFields(JsonObject fields, OptionsAction action)
    {
        var read = action == OptionsAction.Get;
        fields["barcode_hash"] = ReadOnlyString("Barcode Hash", 128, "Unique hash of barcode data");
        fields["category_detail"] = Nested("Category detail", CategoryFields(), nullable: true, readOnly: true);
        if (read) fields["category_detail"]!.AsObject().Remove("label");
        fields["category_path"] = ReadOnlyList(read ? null : "Category path", PathChildren());
        fields["category_name"] = ReadOnlyString("Category Name");
        fields["creation_user"] = Related("Creation User", "user", "/api/user/", readOnly: true);
        var image = Field("image upload", "Image", nullable: true);
        image["max_length"] = 100;
        fields["image"] = image;
        var existingImage = Field("string", "Existing Image", help: "Filename of an existing part image");
        existingImage["allow_blank"] = false;
        fields["existing_image"] = existingImage;
        fields["parameters"] = ReadOnlyList(read ? null : "Parameters", ParameterFields());
        fields["revision_count"] = Field("integer", "Revisions", readOnly: true, nullable: true);
        fields["thumbnail"] = ReadOnlyString("Thumbnail");
        fields["pricing_min"] = DecimalField("Pricing min", readOnly: true);
        fields["pricing_max"] = DecimalField("Pricing max", readOnly: true);
        fields["pricing_updated"] = Field("datetime", "Pricing updated", readOnly: true, nullable: true);
        fields["price_breaks"] = ReadOnlyList(read ? null : "Price breaks", PriceBreakFields());
        fields["allocated_to_build_orders"] = Field("float", "Allocated to build orders", readOnly: true, nullable: true);
        fields["allocated_to_sales_orders"] = Field("float", "Allocated to sales orders", readOnly: true, nullable: true);
        fields["building"] = Field("float", "Building", readOnly: true, nullable: true,
            help: "Quantity of this part currently being in production");
        fields["scheduled_to_build"] = Field("float", "Scheduled to Build", readOnly: true, nullable: true,
            help: "Outstanding quantity of this part scheduled to be built");
        fields["category_default_location"] = Field("integer", "Category default location", readOnly: true, nullable: true);
        fields["in_stock"] = Field("float", "In Stock", readOnly: true, nullable: true);
        fields["ordering"] = Field("float", "On Order", readOnly: true, nullable: true);
        fields["required_for_build_orders"] = Field("integer", "Required for build orders", readOnly: true, nullable: true);
        fields["required_for_sales_orders"] = Field("integer", "Required for sales orders", readOnly: true, nullable: true);
        fields["stock_item_count"] = Field("integer", "Stock Items", readOnly: true, nullable: true);
        fields["total_in_stock"] = Field("float", "Total Stock", readOnly: true, nullable: true);
        fields["external_stock"] = Field("float", "External Stock", readOnly: true, nullable: true);
        fields["unallocated_stock"] = Field("float", "Unallocated Stock", readOnly: true, nullable: true);
        fields["variant_stock"] = Field("float", "Variant Stock", readOnly: true, nullable: true);
    }
}
