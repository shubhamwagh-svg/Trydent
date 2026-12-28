using System;
using CFS.YardOps.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CFS.YardOps.Infrastructure.Migrations;

public partial class RedesignParkingNomenclature : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Legacy active placements were stored with A/B slot semantics and cannot be safely
        // transformed into the new fixed physical-footprint model. Refuse an unsafe migration.
        migrationBuilder.Sql("""
            DO $$
            BEGIN
                IF EXISTS (
                    SELECT 1
                    FROM public.container_placements
                    WHERE removed_at IS NULL
                ) THEN
                    RAISE EXCEPTION 'YardOps parking redesign cannot be applied while active legacy container placements exist. Pick/clear active containers before deploying this migration.';
                END IF;
            END $$;
            """);

        migrationBuilder.AddColumn<string>(
            name: "bay",
            schema: "public",
            table: "parking_spots",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "LEGACY");

        migrationBuilder.AddColumn<string>(
            name: "row_code",
            schema: "public",
            table: "parking_spots",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "LEGACY");

        migrationBuilder.AddColumn<int>(
            name: "stack_number",
            schema: "public",
            table: "parking_spots",
            type: "integer",
            nullable: false,
            defaultValue: 1);

        // Preserve a correctly formatted existing Bay-Stack-Row name when possible.
        // Anything else is made inactive so it cannot accidentally receive new containers.
        migrationBuilder.Sql("""
            UPDATE public.parking_spots
            SET
                bay = upper(split_part(name, '-', 1)),
                stack_number = split_part(name, '-', 2)::integer,
                row_code = upper(split_part(name, '-', 3))
            WHERE name ~ '^[^-]+-[0-9]+-[^-]+$'
              AND split_part(name, '-', 2)::integer > 0
              AND mod(split_part(name, '-', 2)::integer, 2) = 1;

            UPDATE public.parking_spots
            SET
                bay = 'LEGACY',
                row_code = 'ROW' || source_row_number::text,
                stack_number = (GREATEST(source_row_number, 1) * 2) - 1,
                is_active = false
            WHERE bay = 'LEGACY' AND row_code = 'LEGACY';
            """);

        migrationBuilder.AddCheckConstraint(
            name: "ck_parking_spots_stack_odd",
            schema: "public",
            table: "parking_spots",
            sql: "stack_number > 0 AND stack_number % 2 = 1");

        migrationBuilder.CreateIndex(
            name: "IX_parking_spots_client_id_site_id_bay_row_code_stack_number",
            schema: "public",
            table: "parking_spots",
            columns: new[] { "client_id", "site_id", "bay", "row_code", "stack_number" },
            unique: true);

        migrationBuilder.AddColumn<string>(
            name: "bay",
            schema: "public",
            table: "container_placements",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "LEGACY");

        migrationBuilder.AddColumn<int>(
            name: "logical_stack_number",
            schema: "public",
            table: "container_placements",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<string>(
            name: "parking_location",
            schema: "public",
            table: "container_placements",
            type: "character varying(150)",
            maxLength: 150,
            nullable: false,
            defaultValue: "LEGACY");

        migrationBuilder.AddColumn<string>(
            name: "row_code",
            schema: "public",
            table: "container_placements",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            defaultValue: "LEGACY");

        migrationBuilder.AlterColumn<string>(
            name: "position",
            schema: "public",
            table: "container_placements",
            type: "character varying(20)",
            maxLength: 20,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(10)",
            oldMaxLength: 10);

        migrationBuilder.Sql("""
            UPDATE public.container_placements
            SET parking_location = parking_spot_name
            WHERE parking_location = 'LEGACY';
            """);

        migrationBuilder.CreateTable(
            name: "placement_cells",
            schema: "public",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                placement_id = table.Column<Guid>(type: "uuid", nullable: false),
                parking_spot_id = table.Column<Guid>(type: "uuid", nullable: false),
                tier = table.Column<int>(type: "integer", nullable: false),
                occupied_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                released_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_placement_cells", x => x.id);
                table.CheckConstraint("ck_placement_cells_tier_positive", "tier > 0");
                table.ForeignKey(
                    name: "FK_placement_cells_container_placements_placement_id",
                    column: x => x.placement_id,
                    principalSchema: "public",
                    principalTable: "container_placements",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_placement_cells_placement_id",
            schema: "public",
            table: "placement_cells",
            column: "placement_id");

        migrationBuilder.CreateIndex(
            name: "IX_placement_cells_parking_spot_id_tier",
            schema: "public",
            table: "placement_cells",
            columns: new[] { "parking_spot_id", "tier" },
            unique: true,
            filter: "released_at IS NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "placement_cells", schema: "public");

        migrationBuilder.DropIndex(
            name: "IX_parking_spots_client_id_site_id_bay_row_code_stack_number",
            schema: "public",
            table: "parking_spots");

        migrationBuilder.DropCheckConstraint(
            name: "ck_parking_spots_stack_odd",
            schema: "public",
            table: "parking_spots");

        migrationBuilder.DropColumn(name: "bay", schema: "public", table: "parking_spots");
        migrationBuilder.DropColumn(name: "row_code", schema: "public", table: "parking_spots");
        migrationBuilder.DropColumn(name: "stack_number", schema: "public", table: "parking_spots");

        migrationBuilder.DropColumn(name: "bay", schema: "public", table: "container_placements");
        migrationBuilder.DropColumn(name: "logical_stack_number", schema: "public", table: "container_placements");
        migrationBuilder.DropColumn(name: "parking_location", schema: "public", table: "container_placements");
        migrationBuilder.DropColumn(name: "row_code", schema: "public", table: "container_placements");

        migrationBuilder.AlterColumn<string>(
            name: "position",
            schema: "public",
            table: "container_placements",
            type: "character varying(10)",
            maxLength: 10,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "character varying(20)",
            oldMaxLength: 20);
    }
}
