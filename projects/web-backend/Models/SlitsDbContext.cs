using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using System;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;

namespace SlitsWebApi.Models
{
    public class SlitsDbContext : DbContext
    {
        private readonly IHttpContextAccessor _httpContextAccessor;

        public SlitsDbContext(DbContextOptions<SlitsDbContext> options, IHttpContextAccessor httpContextAccessor) : base(options)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        public DbSet<Site> Sites { get; set; } = null!;
        public DbSet<User> Users { get; set; } = null!;
        public DbSet<Role> Roles { get; set; } = null!;
        public DbSet<RfidTag> RfidTags { get; set; } = null!;
        public DbSet<MedicineMaster> MedicineMasters { get; set; } = null!;
        public DbSet<StripInventory> StripInventories { get; set; } = null!;
        public DbSet<InventoryHierarchy> InventoryHierarchies { get; set; } = null!;
        public DbSet<WarehouseLocation> WarehouseLocations { get; set; } = null!;
        public DbSet<LocationTagHistory> LocationTagHistories { get; set; } = null!;
        public DbSet<ReaderEvent> ReaderEvents { get; set; } = null!;
        public DbSet<GateTransaction> GateTransactions { get; set; } = null!;
        public DbSet<SalesTransaction> SalesTransactions { get; set; } = null!;
        public DbSet<ReplenishmentAlert> ReplenishmentAlerts { get; set; } = null!;
        public DbSet<AuditLog> AuditLogs { get; set; } = null!;
        public DbSet<FixedReaderMapping> FixedReaderMappings { get; set; } = null!;
        public DbSet<RawReaderScan> RawReaderScans { get; set; } = null!;

        public int? GetCurrentSiteId()
        {
            var siteIdClaim = _httpContextAccessor.HttpContext?.User?.FindFirst("SiteId")?.Value;
            if (int.TryParse(siteIdClaim, out int siteId))
            {
                return siteId;
            }
            return null;
        }

        public int GetFilterSiteId()
        {
            return GetCurrentSiteId() ?? 0;
        }

        public override int SaveChanges()
        {
            AssignSiteIds();
            return base.SaveChanges();
        }

        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            AssignSiteIds();
            return base.SaveChangesAsync(cancellationToken);
        }

        private void AssignSiteIds()
        {
            var siteId = GetCurrentSiteId();
            if (siteId == null) return;

            var entries = ChangeTracker.Entries()
                .Where(e => e.State == EntityState.Added && e.Entity is ISiteScoped);

            foreach (var entry in entries)
            {
                var entity = (ISiteScoped)entry.Entity;
                if (entity.SiteId == 0)
                {
                    entity.SiteId = siteId.Value;
                }
            }
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Configure primary keys and relations if needed
            modelBuilder.Entity<RfidTag>().HasKey(t => t.Epc);

            // Apply Global Query Filters for ISiteScoped entities
            foreach (var entityType in modelBuilder.Model.GetEntityTypes())
            {
                if (typeof(ISiteScoped).IsAssignableFrom(entityType.ClrType))
                {
                    var parameter = System.Linq.Expressions.Expression.Parameter(entityType.ClrType, "e");
                    var property = System.Linq.Expressions.Expression.Property(parameter, "SiteId");
                    var dbContext = System.Linq.Expressions.Expression.Constant(this);
                    var siteIdValue = System.Linq.Expressions.Expression.Call(dbContext, typeof(SlitsDbContext).GetMethod("GetFilterSiteId")!);
                    var body = System.Linq.Expressions.Expression.Equal(property, siteIdValue);
                    var lambda = System.Linq.Expressions.Expression.Lambda(body, parameter);
                    modelBuilder.Entity(entityType.ClrType).HasQueryFilter(lambda);
                }
            }

            // Seed Sites
            modelBuilder.Entity<Site>().HasData(
                new Site { Id = 1, Name = "SITE-HQ", Description = "Headquarters" },
                new Site { Id = 2, Name = "SITE-WH-01", Description = "Warehouse 01" },
                new Site { Id = 3, Name = "SITE-PROD", Description = "Production Site" },
                new Site { Id = 4, Name = "SITE-RET-01", Description = "Retail Outlet 01" }
            );

            // Seed Roles
            modelBuilder.Entity<Role>().HasData(
                new Role { Id = 1, Name = "Super Admin" },
                new Role { Id = 2, Name = "Warehouse Admin" },
                new Role { Id = 3, Name = "Production Operator" },
                new Role { Id = 4, Name = "Warehouse Operator" },
                new Role { Id = 5, Name = "Retail Manager" },
                new Role { Id = 6, Name = "Retail Cashier" },
                new Role { Id = 7, Name = "Auditor" }
            );

            // Hash default password "Password123!"
            string hashedPwd = HashPassword("Password123!");

            // Seed Users
            modelBuilder.Entity<User>().HasData(
                new User { Id = 1, Email = "superadmin@slits.com", PasswordHash = hashedPwd, UserName = "Super Admin", RoleId = 1, SiteId = 1 },
                new User { Id = 2, Email = "warehouseadmin@slits.com", PasswordHash = hashedPwd, UserName = "Warehouse Admin", RoleId = 2, SiteId = 2 },
                new User { Id = 3, Email = "prodoperator@slits.com", PasswordHash = hashedPwd, UserName = "Production Operator", RoleId = 3, SiteId = 3 },
                new User { Id = 4, Email = "whoperator@slits.com", PasswordHash = hashedPwd, UserName = "Warehouse Operator", RoleId = 4, SiteId = 2 },
                new User { Id = 5, Email = "retailmanager@slits.com", PasswordHash = hashedPwd, UserName = "Retail Manager", RoleId = 5, SiteId = 4 },
                new User { Id = 6, Email = "cashier@slits.com", PasswordHash = hashedPwd, UserName = "Retail Cashier", RoleId = 6, SiteId = 4 },
                new User { Id = 7, Email = "auditor@slits.com", PasswordHash = hashedPwd, UserName = "Auditor", RoleId = 7, SiteId = 1 }
            );

            // Seed Food Products for Cold Storage
            var defaultExpiry = new DateTime(2027, 12, 31, 0, 0, 0, DateTimeKind.Utc);
            var seedCreated = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            modelBuilder.Entity<MedicineMaster>().HasData(
                new MedicineMaster { Id = 1, Name = "Millets (Barnyard / Foxtail)", SKU = "FOOD-MILLET-01", BatchNumber = "B-MILLET-101", LotNumber = "LOT-01", ExpiryDate = defaultExpiry, Manufacturer = "AgroFoods Ltd", MRP = 120.0m, Description = "Storage: Cool Ambient (15-25°C)", SiteId = 1, CreatedAt = seedCreated },
                new MedicineMaster { Id = 2, Name = "Premium Mixed Dry Fruits", SKU = "FOOD-DRYFRUIT-01", BatchNumber = "B-DRYFRUIT-201", LotNumber = "LOT-02", ExpiryDate = defaultExpiry, Manufacturer = "NutriHarvest", MRP = 850.0m, Description = "Storage: Chilled (2-8°C)", SiteId = 1, CreatedAt = seedCreated },
                new MedicineMaster { Id = 3, Name = "Frozen Green Peas (IQF)", SKU = "FOOD-GRNPEAS-01", BatchNumber = "B-PEAS-301", LotNumber = "LOT-03", ExpiryDate = defaultExpiry, Manufacturer = "FrostFresh Agri", MRP = 95.0m, Description = "Storage: Deep Freeze (-18°C)", SiteId = 1, CreatedAt = seedCreated },
                new MedicineMaster { Id = 4, Name = "Processed Tobacco Leaves", SKU = "FOOD-TOBACCO-01", BatchNumber = "B-TOB-401", LotNumber = "LOT-04", ExpiryDate = defaultExpiry, Manufacturer = "GoldenCure Leaf", MRP = 340.0m, Description = "Storage: Controlled Humidity (60-65% RH)", SiteId = 1, CreatedAt = seedCreated },
                new MedicineMaster { Id = 5, Name = "Organic Cold Spices & Seeds", SKU = "FOOD-SPICE-01", BatchNumber = "B-SPICE-501", LotNumber = "LOT-05", ExpiryDate = defaultExpiry, Manufacturer = "PureOrigin Foods", MRP = 220.0m, Description = "Storage: Cool Ambient (15-20°C)", SiteId = 1, CreatedAt = seedCreated }
            );

            // Seed Cold Storage Warehouse Locations
            modelBuilder.Entity<WarehouseLocation>().HasData(
                new WarehouseLocation { Id = 1, LocationCode = "CR1-FREEZE-A1-S1-C1", Warehouse = "Cold Chamber 1 (Deep Freeze -18°C)", Aisle = "Aisle 01", Row = "Rack A", Shelf = "Shelf 1", Compartment = "Bin 01", RfidEpc = "E200470E524068214B040111", SiteId = 1, CreatedAt = seedCreated },
                new WarehouseLocation { Id = 2, LocationCode = "CR2-CHILL-B2-S2-C1", Warehouse = "Cold Chamber 2 (Chilled 4°C)", Aisle = "Aisle 02", Row = "Rack B", Shelf = "Shelf 2", Compartment = "Bin 01", RfidEpc = "E200470E524068214B040222", SiteId = 1, CreatedAt = seedCreated },
                new WarehouseLocation { Id = 3, LocationCode = "CR3-AMB-C1-S3-C2", Warehouse = "Chamber 3 (Cool Ambient 18°C)", Aisle = "Aisle 03", Row = "Rack C", Shelf = "Shelf 3", Compartment = "Bin 02", RfidEpc = "E200470E524068214B040333", SiteId = 1, CreatedAt = seedCreated }
            );
        }

        public static string HashPassword(string password)
        {
            using (var sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(password));
                var sb = new StringBuilder();
                foreach (byte b in bytes)
                {
                    sb.Append(b.ToString("x2"));
                }
                return sb.ToString();
            }
        }
    }
}
