using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MyInvenTree.Core.Modules.Catalog.Parameters;
using MyInvenTree.Infrastructure.Persistence;
using MyInvenTree.Infrastructure.Security;

namespace MyInvenTree.Api.Compatibility;

// All callers must hold account/session/grant locks and the shared catalog
// advisory transaction lock. Never use this helper outside that protocol.
internal static class ParameterMutation
{
    public static ParameterDefinition Definition(CatalogParameterTemplate row) =>
        new(row.Name, row.Description, row.Units, row.Choices, row.Checkbox, row.UniqueMode, row.Enabled);

    public static CatalogAuditEvent Audit(long actor, string resource, long id, string operation,
        object detail, TimeProvider clock, long? recipient = null) => new()
    {
        ActorId = actor, Resource = resource, ResourceId = CategoryAccess.WireId(id),
        Operation = operation, RecipientId = recipient, Detail = JsonSerializer.Serialize(detail),
        CreatedAtUtc = clock.GetUtcNow()
    };

    public static void CreatorGrants(MyInvenTreeDbContext db, CategoryAccess access, long actor,
        string resource, long id, TimeProvider clock)
    {
        foreach (var action in access.Collection("change", resource) ? new[] { "view", "change" } : new[] { "view" })
        {
            db.AuthPermissionGrants.Add(new AuthPermissionGrant
            { AccountId = actor, Resource = resource, ResourceId = CategoryAccess.WireId(id), Action = action });
            db.CatalogAuditEvents.Add(Audit(actor, resource, id, "creator_grant", new { action }, clock, actor));
        }
    }

    public static bool CanCopy(CategoryAccess access) =>
        access.Collection("view", ParameterGrantManager.Value) && access.Collection("add", ParameterGrantManager.Value) &&
        access.Collection("view", ParameterGrantManager.Assignment) && access.Collection("view", ParameterGrantManager.Template);

    public static async Task CheckUniqueAsync(MyInvenTreeDbContext db, CatalogParameterTemplate template,
        ParameterValue value, long except, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Parameter uniqueness requires a catalog transaction.");
        if (!ParameterRules.RequiresUniqueValue(Definition(template))) return;
        var rows = db.CatalogPartParameters.AsNoTracking().Where(p => p.TemplateId == template.Id && p.Id != except);
        bool duplicate;
        if (template.Units.Length > 0 && value.DataNumeric is decimal number)
        {
            // Both modes share this scope since the persistence model is Part-only.
            // Do not pre-round a database range: exact candidate-relative comparison.
            var numbers = await rows.Where(p => p.DataNumeric != null).Select(p => p.DataNumeric!.Value).ToArrayAsync(ct);
            duplicate = numbers.Any(n => ParameterRules.NumericDuplicate(number, n));
        }
        else
        {
            // Use the same PostgreSQL lower() as the generated persistence key;
            // do not mix .NET/DB case mappings for Unicode.
            var normalized = await db.Database.SqlQuery<string>($"SELECT lower({value.Data}) AS \"Value\"").SingleAsync(ct);
            duplicate = await rows.AnyAsync(p => p.NormalizedData == normalized, ct);
        }
        if (duplicate) throw new ParameterValidation("data", "Parameter value must be unique");
    }

    public static async Task CopyDefaultsAsync(MyInvenTreeDbContext db, CategoryAccess access,
        CategorySnapshot categories, CatalogPart part, long actor, TimeProvider clock, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Category defaults require a catalog transaction.");
        if (part.CategoryId is not long category) return;
        var ancestors = categories.Graph.Path(category).Reverse().Select(n => n.Id).ToArray();
        if (ancestors.Length == 0) throw new PartValidation("copy_category_parameters", "Cannot copy category parameters.");
        var assignments = await db.CatalogCategoryParameterTemplates.AsNoTracking()
            .Where(a => ancestors.Contains(a.CategoryId)).ToArrayAsync(ct);
        if (assignments.Length == 0) return;
        var templateIds = assignments.Select(a => a.TemplateId).Distinct().ToArray();
        var templates = await db.CatalogParameterTemplates.AsNoTracking()
            .Where(t => templateIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);
        // All selection occurs under the same catalog lock. Nearest category
        // wins; unique modes are deliberately excluded from default copying.
        var selected = ancestors.SelectMany(id => assignments.Where(a => a.CategoryId == id).OrderBy(a => a.Id))
            .Where(a => templates[a.TemplateId].UniqueMode == 0).DistinctBy(a => a.TemplateId).ToArray();
        if (selected.Length == 0) return;
        if (!CanCopy(access) || !access.Collection("change", PartAccess.Resource) || selected.Any(a =>
            !access.Object("view", a.Id, ParameterGrantManager.Assignment) ||
            !access.Object("view", a.TemplateId, ParameterGrantManager.Template)))
            throw new PartValidation("copy_category_parameters", "Cannot copy category parameters.");
        var created = new List<CatalogPartParameter>();
        foreach (var assignment in selected)
        {
            ParameterValue value;
            try { value = ParameterRules.ValidateValue(Definition(templates[assignment.TemplateId]),
                    assignment.DefaultValue, categoryDefault: true); }
            catch (ParameterValidation)
            { throw new PartValidation("copy_category_parameters", "Cannot copy category parameters."); }
            var row = new CatalogPartParameter
            {
                PartId = part.Id, TemplateId = assignment.TemplateId, Data = value.Data,
                DataNumeric = value.DataNumeric, UpdatedAtUtc = clock.GetUtcNow(), UpdatedById = actor
            };
            db.CatalogPartParameters.Add(row);
            created.Add(row);
        }
        await db.SaveChangesAsync(ct);
        foreach (var row in created)
        {
            CreatorGrants(db, access, actor, ParameterGrantManager.Value, row.Id, clock);
            db.CatalogAuditEvents.Add(Audit(actor, ParameterGrantManager.Value, row.Id,
                "create", new { source = "category_default", row.PartId, row.TemplateId, row.Data, row.DataNumeric }, clock));
        }
        // The caller saves these grants/audit and commits the same Part transaction.
    }
}
