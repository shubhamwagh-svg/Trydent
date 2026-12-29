using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CFS.Admin.Infrastructure.Migrations;

[DbContext(typeof(AdminDbContext))]
[Migration("20261017181500_FixSequencesAndUnlockUsers")]
public sealed class FixSequencesAndUnlockUsers : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_tables WHERE schemaname = 'public' AND tablename = 'RefreshTokens') THEN
        PERFORM setval(pg_get_serial_sequence('"RefreshTokens"', 'DatabaseId'), COALESCE(MAX("DatabaseId"), 0) + 1, false) FROM "RefreshTokens";
    END IF;

    IF EXISTS (SELECT 1 FROM pg_tables WHERE schemaname = 'public' AND tablename = 'Users') THEN
        PERFORM setval(pg_get_serial_sequence('"Users"', 'DatabaseId'), COALESCE(MAX("DatabaseId"), 0) + 1, false) FROM "Users";
        UPDATE "Users" SET "LockoutEnd" = NULL, "FailedLoginCount" = 0 WHERE "LockoutEnd" IS NOT NULL OR "FailedLoginCount" > 0;
    END IF;

    IF EXISTS (SELECT 1 FROM pg_tables WHERE schemaname = 'public' AND tablename = 'Clients') THEN
        PERFORM setval(pg_get_serial_sequence('"Clients"', 'DatabaseId'), COALESCE(MAX("DatabaseId"), 0) + 1, false) FROM "Clients";
    END IF;

    IF EXISTS (SELECT 1 FROM pg_tables WHERE schemaname = 'public' AND tablename = 'Sites') THEN
        PERFORM setval(pg_get_serial_sequence('"Sites"', 'DatabaseId'), COALESCE(MAX("DatabaseId"), 0) + 1, false) FROM "Sites";
    END IF;

    IF EXISTS (SELECT 1 FROM pg_tables WHERE schemaname = 'public' AND tablename = 'UserClientRoles') THEN
        PERFORM setval(pg_get_serial_sequence('"UserClientRoles"', 'DatabaseId'), COALESCE(MAX("DatabaseId"), 0) + 1, false) FROM "UserClientRoles";
    END IF;

    IF EXISTS (SELECT 1 FROM pg_tables WHERE schemaname = 'public' AND tablename = 'UserSites') THEN
        PERFORM setval(pg_get_serial_sequence('"UserSites"', 'DatabaseId'), COALESCE(MAX("DatabaseId"), 0) + 1, false) FROM "UserSites";
    END IF;

    IF EXISTS (SELECT 1 FROM pg_tables WHERE schemaname = 'public' AND tablename = 'PasswordResetTokens') THEN
        PERFORM setval(pg_get_serial_sequence('"PasswordResetTokens"', 'DatabaseId'), COALESCE(MAX("DatabaseId"), 0) + 1, false) FROM "PasswordResetTokens";
    END IF;

    IF EXISTS (SELECT 1 FROM pg_tables WHERE schemaname = 'public' AND tablename = 'AuditLogs') THEN
        PERFORM setval(pg_get_serial_sequence('"AuditLogs"', 'Id'), COALESCE(MAX("Id"), 0) + 1, false) FROM "AuditLogs";
    END IF;
END $$;
""");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
    }
}
