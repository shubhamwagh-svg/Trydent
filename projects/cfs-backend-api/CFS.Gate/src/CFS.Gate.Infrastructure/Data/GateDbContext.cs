using CFS.Gate.Application.Abstractions.Persistence;
using CFS.Gate.Application.Common.Exceptions;
using CFS.Gate.Domain.Entities;
using CFS.Gate.Domain.Entities.Inventory;
using CFS.Gate.Infrastructure.Data.Config;
using CFS.Gate.Infrastructure.Data.Config.Inventory;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CFS.Gate.Infrastructure.Data;

public sealed class GateDbContext(DbContextOptions<GateDbContext> options) : DbContext(options), IUnitOfWork
{
    public DbSet<Visit> Visits => Set<Visit>();
    public DbSet<VisitContainer> VisitContainers => Set<VisitContainer>();
    public DbSet<GateEvent> GateEvents => Set<GateEvent>();
    public DbSet<GateEventContainer> GateEventContainers => Set<GateEventContainer>();
    public DbSet<GateEventImage> Images => Set<GateEventImage>();
    public DbSet<GateDevice> Devices => Set<GateDevice>();
    public DbSet<DeviceEventRecord> DeviceEvents => Set<DeviceEventRecord>();
    public DbSet<GatePass> GatePasses => Set<GatePass>();
    public DbSet<GateCommandInbox> GateCommandInbox => Set<GateCommandInbox>();
    public DbSet<VisitAudit> VisitAudits => Set<VisitAudit>();

    public DbSet<InventoryContainer> InventoryContainers => Set<InventoryContainer>();
    public DbSet<InventoryMove> InventoryMoves => Set<InventoryMove>();
    public DbSet<InventoryHold> InventoryHolds => Set<InventoryHold>();
    public DbSet<InventoryDocument> InventoryDocuments => Set<InventoryDocument>();
    public DbSet<InventoryAlert> InventoryAlerts => Set<InventoryAlert>();
    public DbSet<InventoryAudit> InventoryAudits => Set<InventoryAudit>();
    public DbSet<InventoryStarred> InventoryStarred => Set<InventoryStarred>();
    public DbSet<InventorySavedFilter> InventorySavedFilters => Set<InventorySavedFilter>();
    public DbSet<InventoryCustoms> InventoryCustoms => Set<InventoryCustoms>();
    public DbSet<HighRiskContainer> HighRiskContainers => Set<HighRiskContainer>();
    public DbSet<HighRiskContainerLog> HighRiskContainerLogs => Set<HighRiskContainerLog>();
    public DbSet<HighRiskAlertDelivery> HighRiskAlertDeliveries => Set<HighRiskAlertDelivery>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("public");

        modelBuilder.ApplyConfiguration(new VisitConfiguration());
        modelBuilder.ApplyConfiguration(new VisitContainerConfiguration());
        modelBuilder.ApplyConfiguration(new GateEventConfiguration());
        modelBuilder.ApplyConfiguration(new GateEventContainerConfiguration());
        modelBuilder.ApplyConfiguration(new GateEventImageConfiguration());
        modelBuilder.ApplyConfiguration(new GateDeviceConfiguration());
        modelBuilder.ApplyConfiguration(new DeviceEventConfiguration());
        modelBuilder.ApplyConfiguration(new GatePassConfiguration());
        modelBuilder.ApplyConfiguration(new GateCommandInboxConfiguration());
        modelBuilder.ApplyConfiguration(new VisitAuditConfiguration());

        modelBuilder.ApplyConfiguration(new InventoryContainerConfiguration());
        modelBuilder.ApplyConfiguration(new InventoryMoveConfiguration());
        modelBuilder.ApplyConfiguration(new InventoryHoldConfiguration());
        modelBuilder.ApplyConfiguration(new InventoryDocumentConfiguration());
        modelBuilder.ApplyConfiguration(new InventoryAlertConfiguration());
        modelBuilder.ApplyConfiguration(new InventoryAuditConfiguration());
        modelBuilder.ApplyConfiguration(new InventoryStarredConfiguration());
        modelBuilder.ApplyConfiguration(new InventorySavedFilterConfiguration());
        modelBuilder.ApplyConfiguration(new InventoryCustomsConfiguration());
        modelBuilder.ApplyConfiguration(new HighRiskContainerConfiguration());
        modelBuilder.ApplyConfiguration(new HighRiskContainerLogConfiguration());
        modelBuilder.ApplyConfiguration(new HighRiskAlertDeliveryConfiguration());
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await base.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            try
            {
                foreach (var entry in ex.Entries)
                {
                    var dbValues = await entry.GetDatabaseValuesAsync(cancellationToken);
                    if (dbValues == null)
                    {
                        throw new PersistenceConflictException("A concurrent Gate update conflicted and the entity no longer exists.", ex);
                    }
                    entry.OriginalValues.SetValues(dbValues);
                }
                return await base.SaveChangesAsync(cancellationToken);
            }
            catch (Exception innerEx)
            {
                throw new PersistenceConflictException("A concurrent Gate event update conflicted with this request.", innerEx);
            }
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is PostgresException postgres
            && (postgres.SqlState == PostgresErrorCodes.UniqueViolation
                || postgres.SqlState == PostgresErrorCodes.CheckViolation))
        {
            var detail = !string.IsNullOrWhiteSpace(postgres.Detail) ? postgres.Detail : postgres.MessageText;
            throw new PersistenceConflictException(
                $"A persistence constraint '{postgres.ConstraintName}' was violated: {detail}",
                ex,
                isDeterministic: true);
        }
    }

    public void ClearTracking() => ChangeTracker.Clear();
}
