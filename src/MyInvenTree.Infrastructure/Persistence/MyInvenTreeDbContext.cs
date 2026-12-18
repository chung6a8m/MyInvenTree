using Microsoft.EntityFrameworkCore;

namespace MyInvenTree.Infrastructure.Persistence;

public sealed class MyInvenTreeDbContext(DbContextOptions<MyInvenTreeDbContext> options)
    : DbContext(options)
{
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<AuthUser> AuthUsers => Set<AuthUser>();
    public DbSet<AuthSession> AuthSessions => Set<AuthSession>();
    public DbSet<AuthPermissionGrant> AuthPermissionGrants => Set<AuthPermissionGrant>();

    public DbSet<CatalogPart> CatalogParts => Set<CatalogPart>();
    public DbSet<CatalogCategory> CatalogCategories => Set<CatalogCategory>();
    public DbSet<CatalogAuditEvent> CatalogAuditEvents => Set<CatalogAuditEvent>();

    public DbSet<CatalogParameterTemplate> CatalogParameterTemplates => Set<CatalogParameterTemplate>();
    public DbSet<CatalogCategoryParameterTemplate> CatalogCategoryParameterTemplates => Set<CatalogCategoryParameterTemplate>();
    public DbSet<CatalogPartParameter> CatalogPartParameters => Set<CatalogPartParameter>();
    public DbSet<CatalogCompany> CatalogCompanies => Set<CatalogCompany>();
    public DbSet<CatalogManufacturerPart> CatalogManufacturerParts => Set<CatalogManufacturerPart>();
    public DbSet<CatalogSupplierPart> CatalogSupplierParts => Set<CatalogSupplierPart>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var outbox = modelBuilder.Entity<OutboxMessage>();
        outbox.ToTable("outbox_messages");
        outbox.HasKey(message => message.Id).HasName("pk_outbox_messages");
        outbox.Property(message => message.Id).HasColumnName("id").ValueGeneratedNever();
        outbox.Property(message => message.State).HasColumnName("state").HasMaxLength(32).IsRequired();
        outbox.Property(message => message.Payload).HasColumnName("payload").HasColumnType("jsonb").IsRequired();
        outbox.Property(message => message.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
        outbox.Property(message => message.ProcessedAtUtc).HasColumnName("processed_at_utc");
        outbox.HasIndex(message => new { message.State, message.CreatedAtUtc })
            .HasDatabaseName("ix_outbox_messages_state_created_at_utc");

        var user = modelBuilder.Entity<AuthUser>();
        user.ToTable("auth_users");
        user.HasKey(x => x.Id).HasName("pk_auth_users");
        user.Property(x => x.Id).HasColumnName("id").UseIdentityByDefaultColumn();
        user.Property(x => x.Username).HasColumnName("username").HasMaxLength(150).IsRequired();
        user.Property(x => x.NormalizedUsername).HasColumnName("normalized_username").HasMaxLength(150).IsRequired();
        user.Property(x => x.DisplayName).HasColumnName("display_name").HasMaxLength(300).IsRequired();
        user.Property(x => x.Email).HasColumnName("email").HasMaxLength(320).IsRequired();
        user.Property(x => x.PasswordHash).HasColumnName("password_hash").HasMaxLength(1024).IsRequired();
        user.Property(x => x.IsActive).HasColumnName("is_active");
        user.Property(x => x.IsStaff).HasColumnName("is_staff");
        user.Property(x => x.IsSuperuser).HasColumnName("is_superuser");
        user.HasIndex(x => x.NormalizedUsername).IsUnique().HasDatabaseName("ux_auth_users_normalized_username");

        var session = modelBuilder.Entity<AuthSession>();
        session.ToTable("auth_sessions");
        session.HasKey(x => x.SessionKeyHash).HasName("pk_auth_sessions");
        session.Property(x => x.SessionKeyHash).HasColumnName("session_key_hash").HasMaxLength(64).ValueGeneratedNever();
        session.Property(x => x.CsrfTokenHash).HasColumnName("csrf_token_hash").HasMaxLength(64).IsRequired();
        session.Property(x => x.AccountId).HasColumnName("account_id");
        session.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc");
        session.Property(x => x.ExpiresAtUtc).HasColumnName("expires_at_utc");
        session.Property(x => x.AuthenticatedAtUtc).HasColumnName("authenticated_at_utc");
        session.Property(x => x.RevokedAtUtc).HasColumnName("revoked_at_utc");
        session.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountId)
            .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_auth_sessions_auth_users");
        session.HasIndex(x => x.AccountId).HasDatabaseName("ix_auth_sessions_account_id");
        session.HasIndex(x => x.ExpiresAtUtc).HasDatabaseName("ix_auth_sessions_expires_at_utc");

        var category = modelBuilder.Entity<CatalogCategory>();
        category.ToTable("catalog_categories", t =>
        {
            t.HasCheckConstraint("ck_catalog_categories_id", "id BETWEEN 1 AND 9007199254740991");
            t.HasCheckConstraint("ck_catalog_categories_name", "length(btrim(name)) > 0");
            t.HasCheckConstraint("ck_catalog_categories_not_self", "parent_id IS NULL OR parent_id <> id");
        });
        category.HasKey(x => x.Id).HasName("pk_catalog_categories");
        category.Property(x => x.Id).HasColumnName("id").UseIdentityByDefaultColumn();
        category.Property(x => x.Name).HasColumnName("name").HasMaxLength(100).UseCollation("C").IsRequired();
        category.Property(x => x.Description).HasColumnName("description").HasMaxLength(250).IsRequired();
        category.Property(x => x.ParentId).HasColumnName("parent_id");
        category.Property(x => x.Structural).HasColumnName("structural");
        category.Property(x => x.DefaultKeywords).HasColumnName("default_keywords").HasMaxLength(250);
        category.Property(x => x.Icon).HasColumnName("icon").HasMaxLength(100);
        category.HasOne<CatalogCategory>().WithMany().HasForeignKey(x => x.ParentId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_catalog_categories_parent");
        // Two partial indexes deliberately enforce duplicate roots as well as siblings.
        category.HasIndex(x => x.Name).IsUnique().HasFilter("parent_id IS NULL")
            .HasDatabaseName("ux_catalog_categories_root_name");
        category.HasIndex(x => new { x.ParentId, x.Name }).IsUnique().HasFilter("parent_id IS NOT NULL")
            .HasDatabaseName("ux_catalog_categories_parent_name");
        category.HasIndex(x => x.ParentId).HasDatabaseName("ix_catalog_categories_parent");

        var audit = modelBuilder.Entity<CatalogAuditEvent>();
        audit.ToTable("catalog_audit_events");
        audit.HasKey(x => x.Id).HasName("pk_catalog_audit_events");
        audit.Property(x => x.Id).HasColumnName("id").UseIdentityByDefaultColumn();
        audit.Property(x => x.ActorId).HasColumnName("actor_id");
        audit.Property(x => x.RecipientId).HasColumnName("recipient_id");
        audit.Property(x => x.Resource).HasColumnName("resource").HasMaxLength(128).IsRequired();
        audit.Property(x => x.ResourceId).HasColumnName("resource_id").HasMaxLength(128).IsRequired();
        audit.Property(x => x.Operation).HasColumnName("operation").HasMaxLength(32).IsRequired();
        audit.Property(x => x.Detail).HasColumnName("detail").HasColumnType("jsonb").IsRequired();
        audit.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc");
        audit.HasIndex(x => new { x.Resource, x.ResourceId, x.CreatedAtUtc })
            .HasDatabaseName("ix_catalog_audit_resource");

        var part = modelBuilder.Entity<CatalogPart>();
        part.ToTable("catalog_parts", t =>
        {
            t.HasCheckConstraint("ck_catalog_parts_id", "id BETWEEN 1 AND 9007199254740991");
            t.HasCheckConstraint("ck_catalog_parts_name", "length(btrim(name)) > 0");
            t.HasCheckConstraint("ck_catalog_parts_thresholds", "default_expiry >= 0 AND minimum_stock >= 0 AND maximum_stock >= 0");
        });
        part.HasKey(x => x.Id).HasName("pk_catalog_parts");
        part.Property(x => x.Id).HasColumnName("id").UseIdentityByDefaultColumn();
        part.Property(x => x.Name).HasColumnName("name").HasMaxLength(100).UseCollation("C").IsRequired();
        part.Property(x => x.CategoryId).HasColumnName("category_id");
        part.HasOne<CatalogCategory>().WithMany().HasForeignKey(x => x.CategoryId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_catalog_parts_category");
        part.HasIndex(x => x.CategoryId).HasDatabaseName("ix_catalog_parts_category");
        // The tuple is exact and case-sensitive. PostgreSQL's default NULLS
        // DISTINCT behavior is intentional: null revision is not blank revision.
        // Configurable nonblank IPN-only uniqueness belongs in the locked write service.
        part.HasIndex(x => new { x.Name, x.InternalPartNumber, x.Revision }).IsUnique()
            .HasDatabaseName("ux_catalog_parts_name_ipn_revision");
        part.Property(x => x.Description).HasColumnName("description").HasMaxLength(250).IsRequired();
        part.Property(x => x.InternalPartNumber).HasColumnName("internal_part_number").HasMaxLength(100).UseCollation("C");
        part.Property(x => x.Revision).HasColumnName("revision").HasMaxLength(100).UseCollation("C");
        part.Property(x => x.Units).HasColumnName("units").HasMaxLength(20);
        part.Property(x => x.Keywords).HasColumnName("keywords").HasMaxLength(250);
        part.Property(x => x.Link).HasColumnName("link").HasMaxLength(2000);
        part.Property(x => x.Active).HasColumnName("active");
        part.Property(x => x.Assembly).HasColumnName("assembly");
        part.Property(x => x.Component).HasColumnName("component");
        part.Property(x => x.Purchaseable).HasColumnName("purchaseable");
        part.Property(x => x.Salable).HasColumnName("salable");
        part.Property(x => x.Testable).HasColumnName("testable");
        part.Property(x => x.Trackable).HasColumnName("trackable");
        part.Property(x => x.Virtual).HasColumnName("virtual");
        part.Property(x => x.Consumable).HasColumnName("consumable");
        part.Property(x => x.IsTemplate).HasColumnName("is_template");
        part.Property(x => x.Locked).HasColumnName("locked");
        part.Property(x => x.DefaultExpiry).HasColumnName("default_expiry");
        part.Property(x => x.MinimumStock).HasColumnName("minimum_stock").HasPrecision(19, 6);
        part.Property(x => x.MaximumStock).HasColumnName("maximum_stock").HasPrecision(19, 6);
        part.Property(x => x.CreationDate).HasColumnName("creation_date");

        var catalogParameterTemplates = modelBuilder.Entity<CatalogParameterTemplate>();
        catalogParameterTemplates.ToTable("catalog_parameter_templates", t =>
        {
            t.HasCheckConstraint("ck_catalog_parameter_templates_id", "id BETWEEN 1 AND 9007199254740991");
            t.HasCheckConstraint("ck_catalog_parameter_templates_name", "length(btrim(name)) > 0");
            t.HasCheckConstraint("ck_catalog_parameter_templates_unique_mode", "unique_mode BETWEEN 0 AND 2");
            t.HasCheckConstraint("ck_catalog_parameter_templates_checkbox", "NOT checkbox OR (units = '' AND choices = '')");
        });
        catalogParameterTemplates.HasKey(x => x.Id).HasName("pk_catalog_parameter_templates");
        catalogParameterTemplates.Property(x => x.Id).HasColumnName("id").UseIdentityByDefaultColumn();
        catalogParameterTemplates.Property(x => x.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
        catalogParameterTemplates.Property(x => x.NormalizedName).HasColumnName("normalized_name").IsRequired().HasColumnType("text").HasComputedColumnSql("lower(name)", stored: true).UseCollation("C");
        catalogParameterTemplates.Property(x => x.Description).HasColumnName("description").HasMaxLength(250).IsRequired();
        catalogParameterTemplates.Property(x => x.Units).HasColumnName("units").HasMaxLength(25).IsRequired();
        catalogParameterTemplates.Property(x => x.Choices).HasColumnName("choices").HasMaxLength(5000).IsRequired();
        catalogParameterTemplates.Property(x => x.Checkbox).HasColumnName("checkbox");
        catalogParameterTemplates.Property(x => x.UniqueMode).HasColumnName("unique_mode");
        catalogParameterTemplates.Property(x => x.Enabled).HasColumnName("enabled");
        catalogParameterTemplates.HasIndex(x => x.NormalizedName).IsUnique().HasDatabaseName("ux_catalog_parameter_templates_normalized_name");

        var catalogCategoryParameterTemplates = modelBuilder.Entity<CatalogCategoryParameterTemplate>();
        catalogCategoryParameterTemplates.ToTable("catalog_category_parameter_templates", t =>
        {
            t.HasCheckConstraint("ck_catalog_category_parameter_templates_id", "id BETWEEN 1 AND 9007199254740991");
        });
        catalogCategoryParameterTemplates.HasKey(x => x.Id).HasName("pk_catalog_category_parameter_templates");
        catalogCategoryParameterTemplates.Property(x => x.Id).HasColumnName("id").UseIdentityByDefaultColumn();
        catalogCategoryParameterTemplates.Property(x => x.CategoryId).HasColumnName("category_id");
        catalogCategoryParameterTemplates.Property(x => x.TemplateId).HasColumnName("template_id");
        catalogCategoryParameterTemplates.Property(x => x.DefaultValue).HasColumnName("default_value").HasMaxLength(500).IsRequired();
        catalogCategoryParameterTemplates.HasOne<CatalogCategory>().WithMany().HasForeignKey(x => x.CategoryId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_catalog_category_parameters_category");
        catalogCategoryParameterTemplates.HasOne<CatalogParameterTemplate>().WithMany().HasForeignKey(x => x.TemplateId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_catalog_category_parameters_template");
        catalogCategoryParameterTemplates.HasIndex(x => new { x.CategoryId, x.TemplateId }).IsUnique().HasDatabaseName("ux_catalog_category_parameters_pair");
        catalogCategoryParameterTemplates.HasIndex(x => x.TemplateId).HasDatabaseName("ix_catalog_category_parameters_template");

        var catalogPartParameters = modelBuilder.Entity<CatalogPartParameter>();
        catalogPartParameters.ToTable("catalog_part_parameters", t =>
        {
            t.HasCheckConstraint("ck_catalog_part_parameters_id", "id BETWEEN 1 AND 9007199254740991");
            t.HasCheckConstraint("ck_catalog_part_parameters_numeric", "data_numeric IS NULL OR (data_numeric BETWEEN -79228162514264337593543950335 AND 79228162514264337593543950335 AND scale(data_numeric) <= 28 AND abs(data_numeric) * power(10::numeric, scale(data_numeric)) <= 79228162514264337593543950335)");
        });
        catalogPartParameters.HasKey(x => x.Id).HasName("pk_catalog_part_parameters");
        catalogPartParameters.Property(x => x.Id).HasColumnName("id").UseIdentityByDefaultColumn();
        catalogPartParameters.Property(x => x.PartId).HasColumnName("part_id");
        catalogPartParameters.Property(x => x.TemplateId).HasColumnName("template_id");
        catalogPartParameters.Property(x => x.Data).HasColumnName("data").HasMaxLength(500).IsRequired();
        catalogPartParameters.Property(x => x.NormalizedData).HasColumnName("normalized_data").IsRequired().HasColumnType("text").HasComputedColumnSql("lower(data)", stored: true).UseCollation("C");
        catalogPartParameters.Property(x => x.DataNumeric).HasColumnName("data_numeric").HasColumnType("numeric");
        catalogPartParameters.Property(x => x.Note).HasColumnName("note").HasMaxLength(500).IsRequired();
        catalogPartParameters.Property(x => x.UpdatedAtUtc).HasColumnName("updated_at_utc");
        catalogPartParameters.Property(x => x.UpdatedById).HasColumnName("updated_by_id");
        catalogPartParameters.HasOne<CatalogPart>().WithMany().HasForeignKey(x => x.PartId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_catalog_part_parameters_part");
        catalogPartParameters.HasOne<CatalogParameterTemplate>().WithMany().HasForeignKey(x => x.TemplateId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_catalog_part_parameters_template");
        catalogPartParameters.HasOne<AuthUser>().WithMany().HasForeignKey(x => x.UpdatedById)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_catalog_part_parameters_updated_by");
        catalogPartParameters.HasIndex(x => new { x.PartId, x.TemplateId }).IsUnique().HasDatabaseName("ux_catalog_part_parameters_pair");
        catalogPartParameters.HasIndex(x => new { x.TemplateId, x.NormalizedData }).HasDatabaseName("ix_catalog_part_parameters_template_data");
        catalogPartParameters.HasIndex(x => new { x.TemplateId, x.DataNumeric }).HasDatabaseName("ix_catalog_part_parameters_template_numeric");
        catalogPartParameters.HasIndex(x => x.UpdatedById).HasDatabaseName("ix_catalog_part_parameters_updated_by");

        var company = modelBuilder.Entity<CatalogCompany>();
        company.ToTable("catalog_companies", t =>
        {
            t.HasCheckConstraint("ck_catalog_companies_id", "id BETWEEN 1 AND 9007199254740991");
            t.HasCheckConstraint("ck_catalog_companies_name", "length(btrim(name)) > 0");
            t.HasCheckConstraint("ck_catalog_companies_currency", "currency IN ('AUD','CAD','CNY','EUR','GBP','JPY','NZD','USD')");
        });
        company.HasKey(x => x.Id).HasName("pk_catalog_companies");
        company.Property(x => x.Id).HasColumnName("id").UseIdentityByDefaultColumn();
        company.Property(x => x.Name).HasColumnName("name").HasMaxLength(100).UseCollation("C").IsRequired();
        company.Property(x => x.Description).HasColumnName("description").HasMaxLength(500).IsRequired();
        company.Property(x => x.Website).HasColumnName("website").HasMaxLength(2000).IsRequired();
        company.Property(x => x.Phone).HasColumnName("phone").HasMaxLength(50).IsRequired();
        company.Property(x => x.Email).HasColumnName("email").HasMaxLength(254).UseCollation("C");
        company.Property(x => x.Contact).HasColumnName("contact").HasMaxLength(100).IsRequired();
        company.Property(x => x.Link).HasColumnName("link").HasMaxLength(2000).IsRequired();
        company.Property(x => x.Active).HasColumnName("active");
        company.Property(x => x.IsSupplier).HasColumnName("is_supplier");
        company.Property(x => x.IsManufacturer).HasColumnName("is_manufacturer");
        company.Property(x => x.IsCustomer).HasColumnName("is_customer");
        company.Property(x => x.IsInternal).HasColumnName("is_internal");
        company.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        company.Property(x => x.TaxId).HasColumnName("tax_id").HasMaxLength(50).IsRequired();
        company.HasIndex(x => new { x.Name, x.Email }).IsUnique()
            .HasDatabaseName("ux_catalog_companies_name_email");
        company.HasIndex(x => new { x.Active, x.Name }).HasDatabaseName("ix_catalog_companies_active_name");


        var manufacturerPart = modelBuilder.Entity<CatalogManufacturerPart>();
        manufacturerPart.ToTable("catalog_manufacturer_parts", t =>
        {
            t.HasCheckConstraint("ck_catalog_manufacturer_parts_id", "id BETWEEN 1 AND 9007199254740991");
        });
        manufacturerPart.HasKey(x => x.Id).HasName("pk_catalog_manufacturer_parts");
        manufacturerPart.Property(x => x.Id).HasColumnName("id").UseIdentityByDefaultColumn();
        manufacturerPart.Property(x => x.PartId).HasColumnName("part_id");
        manufacturerPart.Property(x => x.ManufacturerId).HasColumnName("manufacturer_id");
        manufacturerPart.Property(x => x.Mpn).HasColumnName("mpn").HasMaxLength(100).UseCollation("C");
        manufacturerPart.Property(x => x.Description).HasColumnName("description").HasMaxLength(250);
        manufacturerPart.Property(x => x.Link).HasColumnName("link").HasMaxLength(2000);
        manufacturerPart.HasOne<CatalogPart>().WithMany().HasForeignKey(x => x.PartId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_catalog_manufacturer_parts_part");
        manufacturerPart.HasOne<CatalogCompany>().WithMany().HasForeignKey(x => x.ManufacturerId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_catalog_manufacturer_parts_manufacturer");
        manufacturerPart.HasIndex(x => new { x.PartId, x.ManufacturerId, x.Mpn }).IsUnique()
            .HasDatabaseName("ux_catalog_manufacturer_parts_identity");
        manufacturerPart.HasIndex(x => x.ManufacturerId).HasDatabaseName("ix_catalog_manufacturer_parts_manufacturer");

        var supplierPart = modelBuilder.Entity<CatalogSupplierPart>();
        supplierPart.ToTable("catalog_supplier_parts", t =>
        {
            t.HasCheckConstraint("ck_catalog_supplier_parts_id", "id BETWEEN 1 AND 9007199254740991");
            t.HasCheckConstraint("ck_catalog_supplier_parts_pack_quantity_native", "pack_quantity_native > 0");
        });
        supplierPart.HasKey(x => x.Id).HasName("pk_catalog_supplier_parts");
        supplierPart.Property(x => x.Id).HasColumnName("id").UseIdentityByDefaultColumn();
        supplierPart.Property(x => x.PartId).HasColumnName("part_id");
        supplierPart.Property(x => x.SupplierId).HasColumnName("supplier_id");
        supplierPart.Property(x => x.ManufacturerPartId).HasColumnName("manufacturer_part_id");
        supplierPart.Property(x => x.Sku).HasColumnName("sku").HasMaxLength(100).UseCollation("C").IsRequired();
        supplierPart.Property(x => x.Active).HasColumnName("active");
        supplierPart.Property(x => x.Primary).HasColumnName("is_primary");
        supplierPart.Property(x => x.Description).HasColumnName("description").HasMaxLength(250);
        supplierPart.Property(x => x.Link).HasColumnName("link").HasMaxLength(2000);
        supplierPart.Property(x => x.Packaging).HasColumnName("packaging").HasMaxLength(50);
        supplierPart.Property(x => x.PackQuantity).HasColumnName("pack_quantity").HasMaxLength(25).IsRequired();
        supplierPart.Property(x => x.PackQuantityNative).HasColumnName("pack_quantity_native").HasPrecision(20, 10).HasDefaultValue(1m);
        supplierPart.HasOne<CatalogPart>().WithMany().HasForeignKey(x => x.PartId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_catalog_supplier_parts_part");
        supplierPart.HasOne<CatalogCompany>().WithMany().HasForeignKey(x => x.SupplierId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_catalog_supplier_parts_supplier");
        supplierPart.HasOne<CatalogManufacturerPart>().WithMany().HasForeignKey(x => x.ManufacturerPartId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_catalog_supplier_parts_manufacturer_part");
        supplierPart.HasIndex(x => new { x.PartId, x.SupplierId, x.Sku }).IsUnique()
            .HasDatabaseName("ux_catalog_supplier_parts_identity");
        supplierPart.HasIndex(x => x.PartId).IsUnique().HasFilter("is_primary = TRUE")
            .HasDatabaseName("ux_catalog_supplier_parts_primary");
        supplierPart.HasIndex(x => x.SupplierId).HasDatabaseName("ix_catalog_supplier_parts_supplier");
        supplierPart.HasIndex(x => x.ManufacturerPartId).HasDatabaseName("ix_catalog_supplier_parts_manufacturer_part");

        var grant = modelBuilder.Entity<AuthPermissionGrant>();
        grant.ToTable("auth_permission_grants");
        grant.HasKey(x => new { x.AccountId, x.Resource, x.Action, x.ResourceId }).HasName("pk_auth_permission_grants");
        grant.Property(x => x.AccountId).HasColumnName("account_id");
        grant.Property(x => x.Resource).HasColumnName("resource").HasMaxLength(128);
        grant.Property(x => x.Action).HasColumnName("action").HasMaxLength(32);
        grant.Property(x => x.ResourceId).HasColumnName("resource_id").HasMaxLength(128);
        grant.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountId)
            .OnDelete(DeleteBehavior.Cascade).HasConstraintName("fk_auth_permission_grants_auth_users");
    }
}
