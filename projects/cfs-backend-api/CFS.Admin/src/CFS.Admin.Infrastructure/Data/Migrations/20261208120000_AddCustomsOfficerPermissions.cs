using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CFS.Admin.Infrastructure.Migrations;

[DbContext(typeof(AdminDbContext))]
[Migration("20261208120000_AddCustomsOfficerPermissions")]
public sealed class AddCustomsOfficerPermissions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
DO $$
DECLARE
    perm_seq text;
    role_seq text;
BEGIN
    IF EXISTS (SELECT 1 FROM pg_tables WHERE schemaname = 'public' AND tablename = 'Permissions') THEN
        perm_seq := pg_get_serial_sequence('"Permissions"', 'Id');
        IF perm_seq IS NOT NULL THEN
            EXECUTE format('SELECT setval(%L, COALESCE((SELECT MAX("Id") FROM "Permissions"), 0) + 1, false)', perm_seq);
        END IF;

        INSERT INTO "Permissions" ("Code", "Label", "GroupCode", "GroupName", "Icon", "Portal", "DisplayOrder")
        VALUES
            ('customs.module.view', 'View Customs Holds module', 'customs', 'Customs', 'gavel', 'Site', 25),
            ('customs.hold.create', 'Create container holds', 'customs', 'Customs', 'gavel', 'Site', 26),
            ('customs.hold.release', 'Release container holds', 'customs', 'Customs', 'gavel', 'Site', 27)
        ON CONFLICT ("Code") DO NOTHING;
    END IF;

    IF EXISTS (SELECT 1 FROM pg_tables WHERE schemaname = 'public' AND tablename = 'Roles') THEN
        role_seq := pg_get_serial_sequence('"Roles"', 'Id');
        IF role_seq IS NOT NULL THEN
            EXECUTE format('SELECT setval(%L, COALESCE((SELECT MAX("Id") FROM "Roles"), 0) + 1, false)', role_seq);
        END IF;

        IF NOT EXISTS (SELECT 1 FROM "Roles" WHERE "Name" IN ('CustomOfficer', 'CustomsOfficer')) THEN
            INSERT INTO "Roles" ("Name", "DisplayName", "Scope", "Description", "IsSystem", "FullAccess", "CreatedAt")
            VALUES ('CustomOfficer', 'Customs Officer', 3, 'Places and releases customs and inspection holds on yard containers.', true, false, '2026-01-01 00:00:00+00');
        END IF;
    END IF;

    IF EXISTS (SELECT 1 FROM pg_tables WHERE schemaname = 'public' AND tablename = 'RolePermissions') THEN
        -- Grant customs.hold.create, customs.hold.release, customs.module.view, yard-inventory.manage, yard-inventory.view to CustomOfficer / CustomsOfficer only
        INSERT INTO "RolePermissions" ("RoleId", "PermissionId")
        SELECT r."Id", p."Id"
        FROM "Roles" r
        CROSS JOIN "Permissions" p
        WHERE r."Name" IN ('CustomOfficer', 'CustomsOfficer')
          AND p."Code" IN ('customs.hold.create', 'customs.hold.release', 'customs.module.view', 'yard-inventory.manage', 'yard-inventory.view')
        ON CONFLICT ("RoleId", "PermissionId") DO NOTHING;

        -- Ensure non-CustomsOfficer roles do not retain create/release hold permissions
        DELETE FROM "RolePermissions" rp
        USING "Roles" r, "Permissions" p
        WHERE rp."RoleId" = r."Id"
          AND rp."PermissionId" = p."Id"
          AND r."Name" NOT IN ('CustomOfficer', 'CustomsOfficer')
          AND p."Code" IN ('customs.hold.create', 'customs.hold.release');

        -- ClientAdmin / SiteAdmin may view the Customs Holds module
        INSERT INTO "RolePermissions" ("RoleId", "PermissionId")
        SELECT r."Id", p."Id"
        FROM "Roles" r
        CROSS JOIN "Permissions" p
        WHERE r."Name" IN ('ClientAdmin', 'SiteAdmin')
          AND p."Code" = 'customs.module.view'
        ON CONFLICT ("RoleId", "PermissionId") DO NOTHING;
    END IF;
END $$;
""");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
