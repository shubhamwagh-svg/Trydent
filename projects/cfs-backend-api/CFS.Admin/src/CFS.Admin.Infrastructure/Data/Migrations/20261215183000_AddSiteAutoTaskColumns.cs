using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CFS.Admin.Infrastructure.Migrations;

[DbContext(typeof(AdminDbContext))]
[Migration("20261215183000_AddSiteAutoTaskColumns")]
public sealed class AddSiteAutoTaskColumns : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_tables WHERE schemaname = 'public' AND tablename = 'Sites') THEN
        ALTER TABLE "Sites" ADD COLUMN IF NOT EXISTS "AutoTask" text NOT NULL DEFAULT 'off';
        ALTER TABLE "Sites" ADD COLUMN IF NOT EXISTS "AutoTaskUpdatedBy" text NULL;
        ALTER TABLE "Sites" ADD COLUMN IF NOT EXISTS "AutoTaskUpdatedTime" timestamptz NULL;
    END IF;
END $$;
""");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_tables WHERE schemaname = 'public' AND tablename = 'Sites') THEN
        ALTER TABLE "Sites" DROP COLUMN IF EXISTS "AutoTaskUpdatedTime";
        ALTER TABLE "Sites" DROP COLUMN IF EXISTS "AutoTaskUpdatedBy";
        ALTER TABLE "Sites" DROP COLUMN IF EXISTS "AutoTask";
    END IF;
END $$;
""");
    }
}
