using System.Text.Json.Nodes;
using MyInvenTree.Core.Modules.Catalog.Parameters;
using static MyInvenTree.Infrastructure.Security.ParameterGrantManager;

namespace MyInvenTree.Api.Compatibility;

internal static class ParameterMetadata
{
    private static JsonObject Field(string type, string label, bool required = false, bool readOnly = false, bool nullable = false) =>
        new() { ["type"] = type, ["label"] = label, ["required"] = required, ["read_only"] = readOnly, ["allow_null"] = nullable };
    private static JsonObject Text(string label, int max, bool required = false, bool blank = true)
    {
        var result = Field("string", label, required);
        result["max_length"] = max; result["allow_blank"] = blank;
        return result;
    }
    private static JsonObject Bool(string label, bool defaultValue)
    {
        var result = Field("boolean", label);
        result["default"] = defaultValue;
        return result;
    }
    private static JsonObject Model(bool required)
    {
        var result = Field("choice", "Model type", required);
        result["choices"] = new JsonArray(new JsonObject { ["value"] = ParameterRules.ModelType, ["display_name"] = "Part" });
        result["default"] = ParameterRules.ModelType;
        return result;
    }
    private static JsonObject Related(string label, string model, string url, bool required = true)
    {
        var field = Field("related field", label, required);
        field["model"] = model; field["api_url"] = url; field["pk_field"] = "pk"; field["filters"] = new JsonObject();
        return field;
    }
    private static JsonObject Nested(string label, JsonObject children, bool nullable = false) =>
        new() { ["type"] = "nested object", ["label"] = label, ["required"] = false, ["read_only"] = true,
            ["allow_null"] = nullable, ["children"] = children };
    private static JsonObject Fields(string resource, bool reading, bool detail)
    {
        var fields = new JsonObject { ["pk"] = Field("integer", "ID", readOnly: true) };
        if (resource == Template)
        {
            fields["name"] = Text("Name", 100, true, false);
            fields["description"] = Text("Description", 250);
            fields["model_type"] = Model(false);
            fields["units"] = Text("Units", 25);
            fields["choices"] = Text("Choices", 5000);
            fields["checkbox"] = Bool("Checkbox", false);
            fields["enabled"] = Bool("Enabled", true);
            fields["unique"] = new JsonObject { ["type"] = "choice", ["label"] = "Uniqueness", ["required"] = false,
                ["read_only"] = false, ["allow_null"] = false, ["default"] = 0,
                ["choices"] = new JsonArray(new JsonObject { ["value"] = 0, ["display_name"] = "No uniqueness required" },
                    new JsonObject { ["value"] = 1, ["display_name"] = "Unique for model type" },
                    new JsonObject { ["value"] = 2, ["display_name"] = "Globally unique" }) };
            fields["selectionlist"] = Field("integer", "Selection List", readOnly: true, nullable: true);
        }
        else
        {
            fields["template"] = Related("Template", Template, "/api/parameter/template/");
            fields["template_detail"] = Nested("Template detail", Fields(Template, true, true));
            if (detail) fields["template"]!["read_only"] = true;
            if (resource == Assignment)
            {
                fields["category"] = Related("Part Category", "partcategory", "/api/part/category/");
                fields["category_detail"] = Nested("Category detail", new JsonObject
                { ["pk"] = Field("integer", "ID", readOnly: true), ["name"] = Field("string", "Name", readOnly: true) });
                fields["default_value"] = Text("Default Value", 500);
                if (detail) fields["category"]!["read_only"] = true;
            }
            else
            {
                fields["model_type"] = Model(true);
                fields["model_id"] = Field("integer", "Model ID", true);
                fields["data"] = Text("Data", 500, true, false);
                fields["data_numeric"] = Field("float", "Numeric data", readOnly: true, nullable: true);
                fields["note"] = Text("Note", 500);
                fields["updated"] = Field("datetime", "Updated", readOnly: true);
                fields["updated_by"] = Field("integer", "Updated By", readOnly: true, nullable: true);
                fields["updated_by_detail"] = Nested("Updated By detail", new JsonObject
                { ["pk"] = Field("integer", "ID", readOnly: true), ["username"] = Field("string", "Username", readOnly: true),
                    ["name"] = Field("string", "Name", readOnly: true) }, true);
                if (detail) { fields["model_type"]!["read_only"] = true; fields["model_id"]!["read_only"] = true; }
            }
        }
        if (reading)
            foreach (var key in fields.Select(kv => kv.Key).ToArray()) fields[key]!["read_only"] = true;
        return fields;
    }

    public static IResult Build(string resource, bool detail, bool create, bool change, bool delete, HttpRequest request, bool referenced = false)
    {
        var name = resource switch { Template => "Parameter Template", Assignment => "Part Category Parameter Template", _ => "Parameter" };
        var actions = new JsonObject { ["GET"] = Fields(resource, true, detail) };
        if (create) actions["POST"] = Fields(resource, false, false);
        if (change)
        {
            var fields = Fields(resource, false, true);
            if (resource == Template && referenced)
                foreach (var key in new[] { "units", "choices", "checkbox", "unique" })
                    fields[key]!["read_only"] = true;
            actions["PUT"] = fields;
        }
        if (delete) actions["DELETE"] = new JsonObject();
        var body = new JsonObject { ["name"] = name + (detail ? " Detail" : " List"), ["description"] = name,
            ["renders"] = new JsonArray("application/json"), ["parses"] = new JsonArray("application/json"),
            ["model"] = resource, ["actions"] = actions };
        if (OptionsEndpoints.IncludesContext(request)) body["context"] = new JsonObject();
        return Results.Json(body);
    }
}
