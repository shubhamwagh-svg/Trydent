using CFS.Gate.Domain.Entities.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CFS.Gate.Infrastructure.Data.Config.Inventory;

public sealed class InventoryContainerConfiguration : IEntityTypeConfiguration<InventoryContainer>
{
    public void Configure(EntityTypeBuilder<InventoryContainer> builder)
    {
        builder.ToTable("inventory_containers");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.ClientId).HasColumnName("client_id").IsRequired();
        builder.Property(x => x.SiteId).HasColumnName("site_id").IsRequired();
        builder.Property(x => x.ContainerNo).HasColumnName("container_no").HasMaxLength(20).IsRequired();
        builder.Property(x => x.SizeType).HasColumnName("size_type").HasMaxLength(20).IsRequired();
        builder.Property(x => x.IsoCode).HasColumnName("iso_code").HasMaxLength(10);
        builder.Property(x => x.Line).HasColumnName("line").HasMaxLength(50).IsRequired();
        builder.Property(x => x.FullEmpty).HasColumnName("full_empty").HasMaxLength(10).IsRequired();
        builder.Property(x => x.CargoType).HasColumnName("cargo_type").HasMaxLength(20).IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(30).IsRequired();
        builder.Property(x => x.CurrentLocation).HasColumnName("current_location").HasMaxLength(30).IsRequired();
        builder.Property(x => x.YardStatus).HasColumnName("yard_status").HasMaxLength(30).IsRequired();
        builder.Property(x => x.Block).HasColumnName("block").HasMaxLength(10);
        builder.Property(x => x.Row).HasColumnName("row").HasMaxLength(10);
        builder.Property(x => x.Bay).HasColumnName("bay").HasMaxLength(10);
        builder.Property(x => x.Tier).HasColumnName("tier").HasMaxLength(10);
        builder.Property(x => x.LastAction).HasColumnName("last_action").HasMaxLength(50).IsRequired();
        builder.Property(x => x.GateInAt).HasColumnName("gate_in_at");
        builder.Property(x => x.GateOutAt).HasColumnName("gate_out_at");
        builder.Property(x => x.Condition).HasColumnName("condition").HasMaxLength(20).IsRequired();
        builder.Property(x => x.DamageFlag).HasColumnName("damage_flag").IsRequired();
        builder.Property(x => x.ConditionNote).HasColumnName("condition_note");
        builder.Property(x => x.SealNo).HasColumnName("seal_no").HasMaxLength(50);
        builder.Property(x => x.TareWeightKg).HasColumnName("tare_weight_kg");
        builder.Property(x => x.GrossWeightKg).HasColumnName("gross_weight_kg");
        builder.Property(x => x.CustomerName).HasColumnName("customer_name").HasMaxLength(150);
        builder.Property(x => x.Cha).HasColumnName("cha").HasMaxLength(150);
        builder.Property(x => x.BookingNo).HasColumnName("booking_no").HasMaxLength(50);
        builder.Property(x => x.BoeNo).HasColumnName("boe_no").HasMaxLength(50);
        builder.Property(x => x.CargoDescription).HasColumnName("cargo_description");
        builder.Property(x => x.Hazardous).HasColumnName("hazardous").IsRequired();
        builder.Property(x => x.Reefer).HasColumnName("reefer").IsRequired();
        builder.Property(x => x.MaxGrossKg).HasColumnName("max_gross_kg");
        builder.Property(x => x.PayloadKg).HasColumnName("payload_kg");
        builder.Property(x => x.ManufactureDate).HasColumnName("manufacture_date").HasMaxLength(20);
        builder.Property(x => x.Zone).HasColumnName("zone").HasMaxLength(50);
        builder.Property(x => x.TemperatureC).HasColumnName("temperature_c");
        builder.Property(x => x.PowerConnected).HasColumnName("power_connected").IsRequired();
        builder.Property(x => x.GateLocation).HasColumnName("gate_location").HasMaxLength(100);
        builder.Property(x => x.LastMoveAt).HasColumnName("last_move_at");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.HasIndex(x => new { x.ClientId, x.SiteId, x.ContainerNo });
    }
}

public sealed class InventoryMoveConfiguration : IEntityTypeConfiguration<InventoryMove>
{
    public void Configure(EntityTypeBuilder<InventoryMove> builder)
    {
        builder.ToTable("inventory_moves");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.ClientId).HasColumnName("client_id").IsRequired();
        builder.Property(x => x.SiteId).HasColumnName("site_id").IsRequired();
        builder.Property(x => x.ContainerNo).HasColumnName("container_no").HasMaxLength(20).IsRequired();
        builder.Property(x => x.JobId).HasColumnName("job_id").HasMaxLength(50).IsRequired();
        builder.Property(x => x.FromBlock).HasColumnName("from_block").HasMaxLength(10);
        builder.Property(x => x.FromRow).HasColumnName("from_row").HasMaxLength(10);
        builder.Property(x => x.FromBay).HasColumnName("from_bay").HasMaxLength(10);
        builder.Property(x => x.FromTier).HasColumnName("from_tier").HasMaxLength(10);
        builder.Property(x => x.ToBlock).HasColumnName("to_block").HasMaxLength(10).IsRequired();
        builder.Property(x => x.ToRow).HasColumnName("to_row").HasMaxLength(10).IsRequired();
        builder.Property(x => x.ToBay).HasColumnName("to_bay").HasMaxLength(10).IsRequired();
        builder.Property(x => x.ToTier).HasColumnName("to_tier").HasMaxLength(10).IsRequired();
        builder.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(250);
        builder.Property(x => x.Operator).HasColumnName("operator").HasMaxLength(100);
        builder.Property(x => x.Equipment).HasColumnName("equipment").HasMaxLength(50);
        builder.Property(x => x.MovedAt).HasColumnName("moved_at").IsRequired();

        builder.HasIndex(x => new { x.ClientId, x.SiteId, x.ContainerNo });
    }
}

public sealed class InventoryHoldConfiguration : IEntityTypeConfiguration<InventoryHold>
{
    public void Configure(EntityTypeBuilder<InventoryHold> builder)
    {
        builder.ToTable("inventory_holds");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.ClientId).HasColumnName("client_id").IsRequired();
        builder.Property(x => x.SiteId).HasColumnName("site_id").IsRequired();
        builder.Property(x => x.ContainerNo).HasColumnName("container_no").HasMaxLength(20).IsRequired();
        builder.Property(x => x.Ref).HasColumnName("ref").HasMaxLength(50).IsRequired();
        builder.Property(x => x.Type).HasColumnName("type").HasMaxLength(50).IsRequired();
        builder.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(250).IsRequired();
        builder.Property(x => x.Remarks).HasColumnName("remarks");
        builder.Property(x => x.Material).HasColumnName("material").HasMaxLength(200);
        builder.Property(x => x.Notes).HasColumnName("notes").HasMaxLength(1000);
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(20).IsRequired();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").HasMaxLength(100).IsRequired();
        builder.Property(x => x.CreatedByUserId).HasColumnName("created_by_user_id");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.ReleasedBy).HasColumnName("released_by").HasMaxLength(100);
        builder.Property(x => x.ReleasedByUserId).HasColumnName("released_by_user_id");
        builder.Property(x => x.ReleasedAt).HasColumnName("released_at");
        builder.Property(x => x.ReleaseNote).HasColumnName("release_note").HasMaxLength(1000);

        builder.HasIndex(x => new { x.ClientId, x.SiteId, x.ContainerNo });
    }
}

public sealed class InventoryDocumentConfiguration : IEntityTypeConfiguration<InventoryDocument>
{
    public void Configure(EntityTypeBuilder<InventoryDocument> builder)
    {
        builder.ToTable("inventory_documents");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.ClientId).HasColumnName("client_id").IsRequired();
        builder.Property(x => x.SiteId).HasColumnName("site_id").IsRequired();
        builder.Property(x => x.ContainerNo).HasColumnName("container_no").HasMaxLength(20).IsRequired();
        builder.Property(x => x.Type).HasColumnName("type").HasMaxLength(50).IsRequired();
        builder.Property(x => x.FileName).HasColumnName("file_name").HasMaxLength(250).IsRequired();
        builder.Property(x => x.ContentType).HasColumnName("content_type").HasMaxLength(100).IsRequired();
        builder.Property(x => x.SizeBytes).HasColumnName("size_bytes").IsRequired();
        builder.Property(x => x.StorageKey).HasColumnName("storage_key");
        builder.Property(x => x.FileData).HasColumnName("file_data");
        builder.Property(x => x.UploadedBy).HasColumnName("uploaded_by").HasMaxLength(100).IsRequired();
        builder.Property(x => x.UploadedAt).HasColumnName("uploaded_at").IsRequired();

        builder.HasIndex(x => new { x.ClientId, x.SiteId, x.ContainerNo });
    }
}

public sealed class InventoryAlertConfiguration : IEntityTypeConfiguration<InventoryAlert>
{
    public void Configure(EntityTypeBuilder<InventoryAlert> builder)
    {
        builder.ToTable("inventory_alerts");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.ClientId).HasColumnName("client_id").IsRequired();
        builder.Property(x => x.SiteId).HasColumnName("site_id").IsRequired();
        builder.Property(x => x.ContainerNo).HasColumnName("container_no").HasMaxLength(20).IsRequired();
        builder.Property(x => x.At).HasColumnName("at").IsRequired();
        builder.Property(x => x.Level).HasColumnName("level").HasMaxLength(20).IsRequired();
        builder.Property(x => x.Type).HasColumnName("type").HasMaxLength(50).IsRequired();
        builder.Property(x => x.Text).HasColumnName("text").HasMaxLength(500).IsRequired();
        builder.Property(x => x.Status).HasColumnName("status").HasMaxLength(20).IsRequired();

        builder.HasIndex(x => new { x.ClientId, x.SiteId, x.ContainerNo });
    }
}

public sealed class InventoryAuditConfiguration : IEntityTypeConfiguration<InventoryAudit>
{
    public void Configure(EntityTypeBuilder<InventoryAudit> builder)
    {
        builder.ToTable("inventory_audits");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.ClientId).HasColumnName("client_id").IsRequired();
        builder.Property(x => x.SiteId).HasColumnName("site_id").IsRequired();
        builder.Property(x => x.ContainerNo).HasColumnName("container_no").HasMaxLength(20).IsRequired();
        builder.Property(x => x.At).HasColumnName("at").IsRequired();
        builder.Property(x => x.Actor).HasColumnName("actor").HasMaxLength(100).IsRequired();
        builder.Property(x => x.Action).HasColumnName("action").HasMaxLength(50).IsRequired();
        builder.Property(x => x.Text).HasColumnName("text").HasMaxLength(500).IsRequired();
        builder.Property(x => x.PreviousContainerNo).HasColumnName("previous_container_no").HasMaxLength(20);
        builder.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(250);

        builder.HasIndex(x => new { x.ClientId, x.SiteId, x.ContainerNo });
        builder.HasIndex(x => new { x.ClientId, x.SiteId, x.PreviousContainerNo });
    }
}

public sealed class InventoryStarredConfiguration : IEntityTypeConfiguration<InventoryStarred>
{
    public void Configure(EntityTypeBuilder<InventoryStarred> builder)
    {
        builder.ToTable("inventory_starred");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.ClientId).HasColumnName("client_id").IsRequired();
        builder.Property(x => x.SiteId).HasColumnName("site_id").IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(x => x.ContainerNo).HasColumnName("container_no").HasMaxLength(20).IsRequired();
        builder.Property(x => x.StarredAt).HasColumnName("starred_at").IsRequired();

        builder.HasIndex(x => new { x.ClientId, x.SiteId, x.UserId, x.ContainerNo }).IsUnique();
    }
}

public sealed class InventorySavedFilterConfiguration : IEntityTypeConfiguration<InventorySavedFilter>
{
    public void Configure(EntityTypeBuilder<InventorySavedFilter> builder)
    {
        builder.ToTable("inventory_saved_filters");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.ClientId).HasColumnName("client_id").IsRequired();
        builder.Property(x => x.SiteId).HasColumnName("site_id").IsRequired();
        builder.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(x => x.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
        builder.Property(x => x.IsDefault).HasColumnName("is_default").IsRequired();
        builder.Property(x => x.Search).HasColumnName("search");
        builder.Property(x => x.QuickJson).HasColumnName("quick_json");
        builder.Property(x => x.AdvancedJson).HasColumnName("advanced_json");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.HasIndex(x => new { x.ClientId, x.SiteId, x.UserId });
    }
}

public sealed class InventoryCustomsConfiguration : IEntityTypeConfiguration<InventoryCustoms>
{
    public void Configure(EntityTypeBuilder<InventoryCustoms> builder)
    {
        builder.ToTable("inventory_customs");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.ClientId).HasColumnName("client_id").IsRequired();
        builder.Property(x => x.SiteId).HasColumnName("site_id").IsRequired();
        builder.Property(x => x.ContainerNo).HasColumnName("container_no").HasMaxLength(20).IsRequired();
        builder.Property(x => x.CustomsStatus).HasColumnName("customs_status").HasMaxLength(50);
        builder.Property(x => x.Cha).HasColumnName("cha").HasMaxLength(150);
        builder.Property(x => x.BillOfEntry).HasColumnName("bill_of_entry").HasMaxLength(50);
        builder.Property(x => x.Examination).HasColumnName("examination");
        builder.Property(x => x.DutyPayment).HasColumnName("duty_payment").HasMaxLength(50);

        builder.HasIndex(x => new { x.ClientId, x.SiteId, x.ContainerNo }).IsUnique();
    }
}

