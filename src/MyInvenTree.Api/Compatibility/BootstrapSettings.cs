using System.Globalization;
using MyInvenTree.Core.Security;

namespace MyInvenTree.Api.Compatibility;

// Explicit public read-only P1 setting vocabulary. Never enumerate server
// configuration, environment variables, credential settings or other accounts.
internal static class BootstrapSettings
{
    private sealed record Choice(object value, string display_name);
    private sealed record Setting(int Id, string Key, object Value, string Name, string Description,
        string Type, Choice[]? Choices = null);

    private static Setting Bool(int id, string key, bool value, string name, string description) =>
        new(id, key, value, name, description, "boolean");

    private static IEnumerable<Setting> Global(IConfiguration config)
    {
        // Source-audited Part display defaults, shared with the P1 descriptors.
        yield return Bool(1, "PART_COMPONENT", true, "Component", "Parts can be used as sub-components by default");
        yield return Bool(2, "PART_ASSEMBLY", false, "Assembly", "Parts can be assembled from other components by default");
        yield return Bool(3, "PART_PURCHASEABLE", true, "Purchaseable", "Parts are purchaseable by default");
        yield return Bool(4, "PART_SALABLE", false, "Salable", "Parts are salable by default");
        yield return Bool(5, "PART_TRACKABLE", false, "Trackable", "Parts are trackable by default");
        yield return Bool(6, "PART_TEMPLATE", false, "Template", "Parts are templates by default");
        yield return Bool(7, "PART_VIRTUAL", false, "Virtual", "Parts are virtual by default");
        yield return Bool(8, "PART_ENABLE_REVISION", config.GetValue("Compatibility:Part:EnableRevision", true), "Part Revisions", "Display the persisted Part revision field");
        yield return Bool(9, "PART_REVISION_ASSEMBLY_ONLY", false, "Assembly Revision Only", "Only allow revisions for assembly parts");
        yield return Bool(10, "PART_ENABLE_LOCKING", config.GetValue("Compatibility:Part:EnableLocking", true), "Part Locking", "Enable the selected Part lock lifecycle");
        yield return Bool(11, "PART_CREATE_INITIAL", false, "Initial Stock Data", "Stock creation is not implemented in P1");
        yield return Bool(12, "PART_CREATE_SUPPLIER", false, "Initial Supplier Data", "Supplier creation is not implemented in P1");
        yield return Bool(13, "PART_COPY_BOM", false, "Copy Part BOM Data", "BOM copying is not implemented in P1");
        yield return Bool(14, "PART_COPY_PARAMETERS", false, "Copy Part Parameter Data", "Parameter copying is not implemented in P1");
        yield return Bool(15, "STOCK_ENABLE_EXPIRY", false, "Stock Expiry", "Stock expiry is not implemented in P1");
        yield return Bool(16, "LABEL_ENABLE", false, "Enable label printing", "Metadata-only profiles do not enable printing");
        yield return Bool(17, "REPORT_ENABLE", false, "Enable reports", "Reporting is not implemented in P1");
        yield return Bool(18, "BARCODE_ENABLE", false, "Barcode Support", "Barcode workflows are not implemented in P1");
        yield return Bool(19, "BUILDORDER_ENABLED", false, "Build Orders", "Manufacturing is not implemented in P1");
        yield return Bool(20, "PURCHASEORDER_ENABLED", false, "Purchase Orders", "Purchasing is not implemented in P1");
        yield return Bool(21, "SALESORDER_ENABLED", false, "Sales Orders", "Sales is not implemented in P1");
        yield return Bool(22, "RETURNORDER_ENABLED", false, "Return Orders", "Returns are not implemented in P1");
        yield return Bool(23, "TRANSFERORDER_ENABLED", false, "Transfer Orders", "Transfers are not implemented in P1");
        yield return Bool(24, "STOCKTAKE_ENABLE", false, "Stocktake", "Stocktake is not implemented in P1");
        yield return Bool(25, "ENABLE_PLUGINS_INTERFACE", false, "Plugin Interface", "No plugin execution");
        yield return Bool(26, "ENABLE_PLUGINS_NAVIGATION", false, "Plugin Navigation", "No plugin execution");
        yield return Bool(27, "LOGIN_ENABLE_SSO", false, "Single Sign On", "Only password sessions are supported");
        yield return Bool(28, "LOGIN_ENABLE_REG", false, "Registration", "Registration is not implemented");
        yield return Bool(29, "LOGIN_ENABLE_PWD_FORGOT", false, "Password Reset", "Password reset is not implemented");
        yield return Bool(30, "LOGIN_ENFORCE_MFA", false, "Enforce MFA", "P1 supports the approved password-session scope only");
        yield return Bool(31, "AUDIT_LOG_ENABLED", false, "Audit Log", "Business audit screens are not implemented in P1");
        var instance = config["Bootstrap:InstanceName"];
        yield return new(32, "INVENTREE_INSTANCE", string.IsNullOrWhiteSpace(instance) ? "MyInvenTree" : instance,
            "Instance Name", "Public instance display name", "string");
        yield return new(33, "PART_NAME_FORMAT",
            "{{ part.IPN if part.IPN }}{{ ' | ' if part.IPN }}{{ part.name }}{{ ' | ' if part.revision }}{{ part.revision if part.revision }}",
            "Part Name Display Format", "Pinned baseline Part name display format", "string");
        yield return new(34, "INVENTREE_DEFAULT_CURRENCY", "USD", "Default Currency",
            "Pinned metadata vocabulary only; no currency transaction support", "string",
            CompatibilityCurrencyCatalog.DefaultChoices.Select(c =>
                new Choice(c.Code, c.Code + " - " + c.Name)).ToArray());
        yield return Bool(35, "PART_ALLOW_DUPLICATE_IPN", config.GetValue("Compatibility:Part:AllowDuplicateIpn", true),
            "Allow Duplicate IPN", "Allow multiple parts to share the same IPN");
        yield return Bool(36, "PART_ALLOW_EDIT_IPN", config.GetValue("Compatibility:Part:AllowEditIpn", true),
            "Allow Editing IPN", "Allow changing IPN while editing a part");
    }

    private static IEnumerable<Setting> User()
    {
        // Default display preferences for the current actor. There is no
        // persistent per-user settings editor yet; never pretend a saved value.
        yield return Bool(1, "FORMS_CLOSE_USING_ESCAPE", false, "Escape Key Closes Forms", "Use the escape key to close modal forms");
        yield return Bool(2, "STICKY_HEADER", false, "Fixed Navbar", "The navbar position is fixed to the top of the screen");
        yield return Bool(3, "STICKY_TABLE_HEADER", false, "Fixed Table Headers", "Table headers are fixed to the top of the table");
        yield return Bool(4, "ROTATE_TABLE_HEADERS", false, "Rotated Table Headers", "Display table column headers with rotated text");
        yield return Bool(5, "ICONS_IN_NAVBAR", false, "Navigation Icons", "Display icons in the navigation bar");
        yield return Bool(6, "SHOW_SPOTLIGHT", false, "Show Spotlight", "Search navigation is not implemented in P1");
        yield return Bool(7, "ENABLE_PREVIEW_PANEL", false, "Table Preview Panel", "Display a preview panel when selecting items in tables");
        yield return Bool(8, "ENABLE_LAST_BREADCRUMB", false, "Show Last Breadcrumb", "Show the current page in breadcrumbs");
        yield return Bool(9, "NAVIGATION_TREE_PINNED", false, "Pin Navigation Tree", "Display navigation tree permanently");
        yield return Bool(10, "SHOW_EXTRA_MODEL_INFO", false, "Show Extra Model Information", "Display extra information in model selection dropdowns");
        yield return Bool(11, "SHOW_FULL_LOCATION_IN_TABLES", false, "Show full stock location in tables", "Display location path in tables");
        yield return Bool(12, "SHOW_FULL_CATEGORY_IN_TABLES", false, "Show full part categories in tables", "Display category path in tables");
        yield return Bool(13, "DISPLAY_ITEMS_FINAL_LEVEL", false, "Display Items at Final Level", "Display items at the final hierarchy level");
        yield return Bool(14, "DISPLAY_HISTORY_TAB", false, "Show Change History", "Business audit screens are not implemented");
        yield return Bool(15, "DISPLAY_STOCKTAKE_TAB", false, "Show Stock History", "Stock history is not implemented");
        yield return Bool(16, "USE_TABLE_NAVIGATION", true, "Enable Filtered Detail Navigation", "Persist filtered detail navigation parameters to the view URL");
        yield return new(17, "DATE_DISPLAY_FORMAT", "YYYY-MM-DD", "Date Format",
            "Preferred format for displaying dates", "string",
            [new("YYYY-MM-DD", "2022-02-22"), new("YYYY/MM/DD", "2022/22/22"),
             new("DD-MM-YYYY", "22-02-2022"), new("DD/MM/YYYY", "22/02/2022"),
             new("MM-DD-YYYY", "02-22-2022"), new("MM/DD/YYYY", "02/22/2022"), new("MMM DD YYYY", "Feb 22 2022")]);
    }

    private static Dictionary<string, object?> Project(Setting setting, long? user)
    {
        var row = new Dictionary<string, object?>
        {
            ["pk"] = setting.Id, ["key"] = setting.Key, ["value"] = setting.Value,
            ["name"] = setting.Name, ["description"] = setting.Description,
            ["type"] = setting.Type, ["units"] = "", ["choices"] = setting.Choices ?? [],
            ["model_name"] = null, ["model_filters"] = null, ["api_url"] = null,
            ["typ"] = user.HasValue ? "user" : "inventree", ["confirm"] = false,
            ["confirm_text"] = "", ["flags"] = Array.Empty<string>()
        };
        // Pinned React SettingItem disables edits/toggles via read_only.
        // User defaults are just as read-only as global settings in P1.
        row["read_only"] = true;
        if (user.HasValue) row["user"] = user.Value;
        return row;
    }

    internal static IResult GlobalSettings(HttpContext context, IConfiguration configuration)
    {
        Security.AuthTransport.NoStore(context);
        return Results.Json(Global(configuration).Select(setting => Project(setting, null)).ToArray());
    }

    internal static IResult UserSettings(HttpContext context, ICurrentActor actor)
    {
        Security.AuthTransport.NoStore(context);
        if (!actor.IsAuthenticated || !long.TryParse(actor.SubjectId, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
            return Results.Json(new { detail = "Authentication credentials were not provided." }, statusCode: 401);
        return Results.Json(User().Select(setting => Project(setting, id)).ToArray());
    }
}
