using CFS.Admin.Domain;
using Microsoft.EntityFrameworkCore;

namespace CFS.Admin.Infrastructure;

public sealed class AdminDbContext(DbContextOptions<AdminDbContext> options) : DbContext(options)
{
    public DbSet<Client> Clients => Set<Client>(); 
    public DbSet<Site> Sites => Set<Site>();
    public DbSet<SiteLocation> SiteLocations => Set<SiteLocation>();
    public DbSet<User> Users => Set<User>(); 
    public DbSet<Role> Roles => Set<Role>(); 
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<UserSite> UserSites => Set<UserSite>(); 
    public DbSet<UserClientRole> UserClientRoles => Set<UserClientRole>(); 
    public DbSet<UserCredential> UserCredentials => Set<UserCredential>(); 
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>(); 
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>(); 
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Notification> Notifications => Set<Notification>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Client>().HasKey(x => x.DatabaseId);
        b.Entity<Client>().HasIndex(x => x.Id).IsUnique();
        b.Entity<Client>().Property(x => x.Name).HasMaxLength(150);

        b.Entity<Site>().HasKey(x => x.DatabaseId);
        b.Entity<Site>().HasIndex(x => x.Id).IsUnique();
        b.Entity<Site>().HasIndex(x => new { x.ClientDatabaseId, x.Code }).IsUnique();
        b.Entity<Site>().Property(x => x.AutoTask).HasDefaultValue("off").IsRequired();
        b.Entity<Site>().HasOne(x => x.Client).WithMany(x => x.Sites).HasForeignKey(x => x.ClientDatabaseId).OnDelete(DeleteBehavior.Restrict);

        b.Entity<SiteLocation>().HasKey(x => x.DatabaseId);
        b.Entity<SiteLocation>().HasIndex(x => x.Id).IsUnique();
        b.Entity<SiteLocation>().HasIndex(x => new { x.SiteDatabaseId, x.Code }).IsUnique();
        b.Entity<SiteLocation>().HasOne(x => x.Site).WithMany(x => x.Locations).HasForeignKey(x => x.SiteDatabaseId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<Role>().HasKey(x => x.Id);
        b.Entity<Role>().Property(x => x.Id).UseIdentityByDefaultColumn();
        b.Entity<Role>().HasIndex(x => x.Name).IsUnique();
        b.Entity<Role>().Property(x => x.DisplayName).HasMaxLength(200);
        b.Entity<Role>().Property(x => x.Description).HasMaxLength(500);

        b.Entity<Permission>().HasKey(x => x.Id);
        b.Entity<Permission>().HasIndex(x => x.Code).IsUnique();
        b.Entity<Permission>().Property(x => x.Code).HasMaxLength(100);
        b.Entity<Permission>().Property(x => x.Label).HasMaxLength(200);
        b.Entity<Permission>().Property(x => x.GroupCode).HasMaxLength(100);
        b.Entity<Permission>().Property(x => x.GroupName).HasMaxLength(200);
        b.Entity<Permission>().Property(x => x.Icon).HasMaxLength(50);
        b.Entity<Permission>().Property(x => x.Portal).HasMaxLength(20);

        b.Entity<RolePermission>().HasKey(x => new { x.RoleId, x.PermissionId });
        b.Entity<RolePermission>().HasOne(x => x.Role).WithMany(x => x.RolePermissions).HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<RolePermission>().HasOne(x => x.Permission).WithMany(x => x.RolePermissions).HasForeignKey(x => x.PermissionId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<User>().HasKey(x => x.DatabaseId);
        b.Entity<User>().HasIndex(x => x.Id).IsUnique();
        b.Entity<User>().HasIndex(x => x.NormalizedUserName).IsUnique();
        b.Entity<User>().HasIndex(x => x.NormalizedEmail).IsUnique().HasFilter("\"NormalizedEmail\" IS NOT NULL");

        b.Entity<UserCredential>().HasKey(x => x.UserDatabaseId);
        b.Entity<UserCredential>().HasOne(x => x.User).WithOne(x => x.Credential).HasForeignKey<UserCredential>(x => x.UserDatabaseId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<UserSite>().HasKey(x => x.DatabaseId);
        b.Entity<UserSite>().HasIndex(x => new { x.UserDatabaseId, x.SiteDatabaseId, x.RoleId }).IsUnique();
        b.Entity<UserSite>().HasOne(x => x.User).WithMany(x => x.UserSites).HasForeignKey(x => x.UserDatabaseId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<UserSite>().HasOne(x => x.Site).WithMany(x => x.UserSites).HasForeignKey(x => x.SiteDatabaseId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<UserSite>().HasOne(x => x.Role).WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Restrict);

        b.Entity<UserClientRole>().HasKey(x => x.DatabaseId);
        b.Entity<UserClientRole>().HasIndex(x => new { x.UserDatabaseId, x.ClientDatabaseId, x.RoleId }).IsUnique();
        b.Entity<UserClientRole>().HasOne(x => x.User).WithMany(x => x.ClientRoles).HasForeignKey(x => x.UserDatabaseId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<UserClientRole>().HasOne(x => x.Client).WithMany().HasForeignKey(x => x.ClientDatabaseId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<UserClientRole>().HasOne(x => x.Role).WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Restrict);

        b.Entity<RefreshToken>().HasKey(x => x.DatabaseId);
        b.Entity<RefreshToken>().HasIndex(x => x.TokenHash).IsUnique();
        b.Entity<RefreshToken>().HasOne(x => x.User).WithMany(x => x.RefreshTokens).HasForeignKey(x => x.UserDatabaseId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<PasswordResetToken>().HasKey(x => x.DatabaseId);
        b.Entity<PasswordResetToken>().HasIndex(x => x.TokenHash).IsUnique();
        b.Entity<PasswordResetToken>().HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserDatabaseId).OnDelete(DeleteBehavior.Cascade);

        b.Entity<AuditLog>().HasKey(x => x.Id);

        b.Entity<Notification>().HasKey(x => x.DatabaseId);
        b.Entity<Notification>().HasIndex(x => x.Id).IsUnique();
        b.Entity<Notification>().HasIndex(x => new { x.UserId, x.IsRead });

        var seedDate = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        b.Entity<Role>().HasData(
            new Role { Id = 1, Name = SystemRoles.SystemAdmin, DisplayName = "System Administrator", Scope = RoleScope.System, Description = "Full system access across all portals.", IsSystem = true, FullAccess = true, CreatedAt = seedDate },
            new Role { Id = 2, Name = SystemRoles.ClientAdmin, DisplayName = "Client Administrator", Scope = RoleScope.Client, Description = "Manages client-level settings, sites, and users.", IsSystem = true, FullAccess = false, CreatedAt = seedDate },
            new Role { Id = 3, Name = SystemRoles.SiteAdmin, DisplayName = "Site Administrator", Scope = RoleScope.Site, Description = "Manages site operations, dock schedules, and site users.", IsSystem = true, FullAccess = false, CreatedAt = seedDate },
            new Role { Id = 4, Name = SystemRoles.User, DisplayName = "User", Scope = RoleScope.Site, Description = "Standard site user.", IsSystem = true, FullAccess = false, CreatedAt = seedDate },
            new Role { Id = 5, Name = SystemRoles.GateOperator, DisplayName = "Gate Operator", Scope = RoleScope.Site, Description = "Handles inbound and outbound gate events and inspections.", IsSystem = true, FullAccess = false, CreatedAt = seedDate });
    }
}
