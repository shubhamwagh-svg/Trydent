using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace CFS.YardOps.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "public");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:postgis", ",,");

            migrationBuilder.CreateTable(
                name: "container_placements",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    site_id = table.Column<Guid>(type: "uuid", nullable: false),
                    parking_spot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    parking_spot_name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    container_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    size = table.Column<int>(type: "integer", nullable: false),
                    tier = table.Column<int>(type: "integer", nullable: false),
                    position = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    placement_point = table.Column<Point>(type: "geometry (point, 4326)", nullable: false),
                    placed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    removed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    removed_by_event_id = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_container_placements", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "text", nullable: false),
                    payload = table.Column<string>(type: "text", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attempt_count = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_outbox_messages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "parking_spots",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    site_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_row_number = table.Column<int>(type: "integer", nullable: false),
                    name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    boundary = table.Column<Polygon>(type: "geometry (polygon, 4326)", nullable: false),
                    center = table.Column<Point>(type: "geometry (point, 4326)", nullable: true),
                    max_tier = table.Column<int>(type: "integer", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_parking_spots", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "yard_events",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    site_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_event_id = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    visit_id = table.Column<string>(type: "text", nullable: false),
                    event_type = table.Column<string>(type: "text", nullable: false),
                    event_status = table.Column<int>(type: "integer", nullable: false),
                    device_id = table.Column<string>(type: "text", nullable: false),
                    captured_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    event_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    container_number = table.Column<string>(type: "text", nullable: false),
                    container_confidence = table.Column<double>(type: "double precision", nullable: false),
                    container_size = table.Column<int>(type: "integer", nullable: false),
                    gps_point = table.Column<Point>(type: "geometry (point, 4326)", nullable: false),
                    altitude = table.Column<double>(type: "double precision", nullable: true),
                    accuracy_meters = table.Column<double>(type: "double precision", nullable: true),
                    fix_type = table.Column<string>(type: "text", nullable: true),
                    satellites = table.Column<int>(type: "integer", nullable: true),
                    hdop = table.Column<double>(type: "double precision", nullable: true),
                    gps_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    sensor_type = table.Column<string>(type: "text", nullable: true),
                    sensor_id = table.Column<string>(type: "text", nullable: true),
                    distance_mm = table.Column<double>(type: "double precision", nullable: true),
                    pickup_detected = table.Column<bool>(type: "boolean", nullable: true),
                    drop_detected = table.Column<bool>(type: "boolean", nullable: true),
                    sensor_timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    parking_spot_id = table.Column<Guid>(type: "uuid", nullable: true),
                    parking_spot_name = table.Column<string>(type: "text", nullable: true),
                    placement_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_yard_events", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "placement_slots",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    placement_id = table.Column<Guid>(type: "uuid", nullable: false),
                    parking_spot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tier = table.Column<int>(type: "integer", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    occupied_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    released_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_placement_slots", x => x.id);
                    table.ForeignKey(
                        name: "FK_placement_slots_container_placements_placement_id",
                        column: x => x.placement_id,
                        principalSchema: "public",
                        principalTable: "container_placements",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "yard_event_images",
                schema: "public",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    yard_event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    image_type = table.Column<string>(type: "text", nullable: false),
                    camera_id = table.Column<string>(type: "text", nullable: false),
                    captured_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    storage_key = table.Column<string>(type: "text", nullable: false),
                    url = table.Column<string>(type: "text", nullable: false),
                    content_type = table.Column<string>(type: "text", nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_yard_event_images", x => x.id);
                    table.ForeignKey(
                        name: "FK_yard_event_images_yard_events_yard_event_id",
                        column: x => x.yard_event_id,
                        principalSchema: "public",
                        principalTable: "yard_events",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_container_placements_client_id_site_id_container_number",
                schema: "public",
                table: "container_placements",
                columns: new[] { "client_id", "site_id", "container_number" },
                unique: true,
                filter: "removed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_outbox_messages_processed_at",
                schema: "public",
                table: "outbox_messages",
                column: "processed_at");

            migrationBuilder.CreateIndex(
                name: "IX_parking_spots_boundary",
                schema: "public",
                table: "parking_spots",
                column: "boundary")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "IX_parking_spots_client_id_site_id_source_row_number",
                schema: "public",
                table: "parking_spots",
                columns: new[] { "client_id", "site_id", "source_row_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_placement_slots_parking_spot_id_tier_position",
                schema: "public",
                table: "placement_slots",
                columns: new[] { "parking_spot_id", "tier", "position" },
                unique: true,
                filter: "released_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_placement_slots_placement_id",
                schema: "public",
                table: "placement_slots",
                column: "placement_id");

            migrationBuilder.CreateIndex(
                name: "IX_yard_event_images_yard_event_id",
                schema: "public",
                table: "yard_event_images",
                column: "yard_event_id");

            migrationBuilder.CreateIndex(
                name: "IX_yard_events_client_id_site_id_source_event_id",
                schema: "public",
                table: "yard_events",
                columns: new[] { "client_id", "site_id", "source_event_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "public");

            migrationBuilder.DropTable(
                name: "parking_spots",
                schema: "public");

            migrationBuilder.DropTable(
                name: "placement_slots",
                schema: "public");

            migrationBuilder.DropTable(
                name: "yard_event_images",
                schema: "public");

            migrationBuilder.DropTable(
                name: "container_placements",
                schema: "public");

            migrationBuilder.DropTable(
                name: "yard_events",
                schema: "public");
        }
    }
}
