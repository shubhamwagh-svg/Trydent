using System.IO.Compression;
using System.Security.Claims;
using CFS.YardOps.Api.Authorization;
using CFS.YardOps.Api.ExceptionHandling;
using CFS.YardOps.Api.Hubs;
using CFS.YardOps.Application;
using CFS.YardOps.Application.Abstractions;
using CFS.YardOps.Infrastructure;
using CFS.YardOps.Infrastructure.Data;
using FastEndpoints;
using FastEndpoints.Swagger;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using CFS.YardOps.Api.Swagger;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IRequestContextAccessor, HttpRequestContextAccessor>();
// Azure SignalR configuration
builder.Services.AddSignalR(o =>
{
    o.KeepAliveInterval = TimeSpan.FromSeconds(15);
    o.ClientTimeoutInterval = TimeSpan.FromSeconds(30);
})
.AddAzureSignalR();

// Existing SignalR dispatcher
builder.Services.AddSingleton<
    ITaskRealtimeDispatcher,
    SignalRTaskRealtimeDispatcher>();

// Azure SignalR task event notifier
builder.Services.AddSingleton<
    ITaskEventNotifier,
    AzureSignalRTaskEventNotifier>();

//builder.Services.AddFastEndpoints().SwaggerDocument(o =>
//{
//    o.EnableJWTBearerAuth = true;
//    o.ExcludeNonFastEndpoints = true;
//    o.AutoTagPathSegmentIndex = 0;
//    o.DocumentSettings = s =>
//    {
//        s.DocumentName = "v1";
//        s.Title = "CFS YardOps & Task API";
//        s.Version = "v1";
//    };
//});

builder.Services.AddFastEndpoints().SwaggerDocument(o =>
{
    o.EnableJWTBearerAuth = true;

    o.ExcludeNonFastEndpoints = true;

    o.AutoTagPathSegmentIndex = 0;

    o.DocumentSettings = s =>
    {
        s.DocumentName = "v1";

        s.Title = "CFS YardOps & Task API";

        s.Version = "v1";

        // Include the existing SignalR negotiation
        // operation in every generated Swagger document.
        s.DocumentProcessors.Add(
            new SignalRDocumentProcessor());
    };
});

// Compressed JSON: GET /yard-events/recent sends thousands of rows. Tokens travel in headers, not in response bodies,
// so compressing over HTTPS is safe here. Fastest: the lists are built per request, so CPU time counts.
builder.Services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    o.Providers.Add<BrotliCompressionProvider>();
    o.Providers.Add<GzipCompressionProvider>();
});
builder.Services.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);

var signingKey = JwtPublicKeyLoader.Load(builder.Configuration["Jwt:PublicKeyPath"] ?? "keys/dev-public.pem");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidateAudience = true,
            ValidAudience = builder.Configuration["Jwt:Audience"],
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = "unique_name",
            RoleClaimType = "role"
        };
        o.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/api/tasks/hub"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();

builder.Services.AddCors(o => o.AddPolicy("cfs", p =>
{
    if (builder.Environment.IsDevelopment())
    {
        p.SetIsOriginAllowed(_ => true)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .WithExposedHeaders("Idempotency-Key")
            .AllowCredentials();
    }
    else
    {
        var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? ["http://localhost:4200"];
        p.WithOrigins(origins.Select(x => x.TrimEnd('/')).ToArray())
            .AllowAnyHeader()
            .AllowAnyMethod()
            .WithExposedHeaders("Idempotency-Key")
            .AllowCredentials();
    }
}));

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor
        | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 100 * 1024 * 1024);

var app = builder.Build();

app.UseForwardedHeaders();
app.UseResponseCompression();

app.UseCors("cfs");

// Support both /api/display-settings/{module} and /display-settings/{module} (and /tasks/display-settings)
app.Use(async (context, next) =>
{
    var path = context.Request.Path.Value;
    if (!string.IsNullOrEmpty(path))
    {
        if (path.StartsWith("/display-settings/", StringComparison.OrdinalIgnoreCase))
        {
            context.Request.Path = "/api" + path;
        }
        else if (string.Equals(path, "/tasks/display-settings", StringComparison.OrdinalIgnoreCase))
        {
            context.Request.Path = "/api/tasks/display-settings";
        }
    }
    await next();
});

app.UseMiddleware<ApiExceptionMiddleware>();
app.UseSwaggerGen();

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<SignalRScopeMiddleware>();
app.UseFastEndpoints(c =>
{
    c.Endpoints.Configurator = ConfigureEndpointSwaggerTags;
});

app.MapHealthChecks("/health");
app.MapHealthChecks("/health/ready");
app.MapHub<TaskUpdatesHub>("/api/tasks/hub").RequireCors("cfs");

// Auto-create required tables if not already present in the database
using (var scope = app.Services.CreateScope())
{
    try
    {
        var db = scope.ServiceProvider.GetRequiredService<YardOpsDbContext>();
        await db.Database.ExecuteSqlRawAsync(@"
            CREATE TABLE IF NOT EXISTS public.task_rules (
                id VARCHAR(50) PRIMARY KEY,
                client_id UUID NOT NULL,
                site_id UUID NOT NULL,
                name VARCHAR(200) NOT NULL,
                category VARCHAR(100) NOT NULL,
                description TEXT,
                container_types_json TEXT NOT NULL DEFAULT '[]',
                container_sizes_json TEXT NOT NULL DEFAULT '[]',
                movement_categories_json TEXT NOT NULL DEFAULT '[]',
                special_handling_json TEXT NOT NULL DEFAULT '[]',
                blocks_json TEXT NOT NULL DEFAULT '[]',
                slots_json TEXT NOT NULL DEFAULT '{}',
                ground_slots INT NOT NULL DEFAULT 0,
                priority VARCHAR(50) NOT NULL DEFAULT 'Medium',
                active BOOLEAN NOT NULL DEFAULT TRUE,
                icon VARCHAR(50),
                tone VARCHAR(50),
                created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                is_deleted BOOLEAN NOT NULL DEFAULT FALSE
            );
            CREATE INDEX IF NOT EXISTS ix_task_rules_client_site ON public.task_rules(client_id, site_id);
            CREATE UNIQUE INDEX IF NOT EXISTS uq_task_rules_site_lower_name ON public.task_rules(site_id, lower(name)) WHERE (is_deleted = FALSE);

            CREATE TABLE IF NOT EXISTS public.user_task_display_settings (
                id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
                client_id UUID NOT NULL,
                site_id UUID NOT NULL,
                user_id UUID NOT NULL,
                settings_json TEXT NOT NULL DEFAULT '{}',
                updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
            );
            CREATE UNIQUE INDEX IF NOT EXISTS uq_user_task_display_settings_client_site_user 
                ON public.user_task_display_settings(client_id, site_id, user_id);

            CREATE TABLE IF NOT EXISTS public.user_display_settings (
                id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
                user_id VARCHAR(150) NOT NULL,
                module VARCHAR(50) NOT NULL,
                settings_json TEXT NOT NULL,
                saved_at TIMESTAMPTZ NULL,
                updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
            );
            CREATE UNIQUE INDEX IF NOT EXISTS uq_user_display_settings_user_module
                ON public.user_display_settings(user_id, module);

            INSERT INTO public.user_display_settings (id, user_id, module, settings_json, saved_at, updated_at)
            SELECT DISTINCT ON (user_id)
                gen_random_uuid(),
                user_id::text,
                'tasks',
                settings_json,
                NULL,
                updated_at
            FROM public.user_task_display_settings
            ORDER BY user_id, updated_at DESC
            ON CONFLICT (user_id, module) DO NOTHING;

            ALTER TABLE public.yard_tasks ADD COLUMN IF NOT EXISTS container_size VARCHAR(20);

            -- 1. Backfill from container_placements for all tasks
            UPDATE public.yard_tasks t
            SET container_size = CASE WHEN cp.size = 1 THEN '40FT' ELSE '20FT' END
            FROM (
                SELECT DISTINCT ON (LOWER(TRIM(container_number))) LOWER(TRIM(container_number)) as c_num, size
                FROM public.container_placements
                ORDER BY LOWER(TRIM(container_number)), placed_at DESC
            ) cp
            WHERE (t.container_size IS NULL OR t.container_size = '')
              AND LOWER(TRIM(t.container_no)) = cp.c_num;

            -- 2. Backfill from yard_events for all tasks
            UPDATE public.yard_tasks t
            SET container_size = CASE WHEN ye.container_size = 1 THEN '40FT' ELSE '20FT' END
            FROM (
                SELECT DISTINCT ON (LOWER(TRIM(container_number))) LOWER(TRIM(container_number)) as c_num, container_size
                FROM public.yard_events
                ORDER BY LOWER(TRIM(container_number)), event_timestamp DESC
            ) ye
            WHERE (t.container_size IS NULL OR t.container_size = '')
              AND LOWER(TRIM(t.container_no)) = ye.c_num;

            -- 3. Backfill from notes for all tasks
            UPDATE public.yard_tasks
            SET container_size = '45FT'
            WHERE (container_size IS NULL OR container_size = '')
              AND (UPPER(notes) LIKE '%45FT%' OR UPPER(notes) LIKE '%45 FT%' OR UPPER(notes) LIKE '%45''%');

            UPDATE public.yard_tasks
            SET container_size = '40FT'
            WHERE (container_size IS NULL OR container_size = '')
              AND (UPPER(notes) LIKE '%40FT%' OR UPPER(notes) LIKE '%40 FT%' OR UPPER(notes) LIKE '%40''%' OR UPPER(notes) LIKE '%40HC%' OR UPPER(notes) LIKE '%40GP%');

            UPDATE public.yard_tasks
            SET container_size = '20FT'
            WHERE (container_size IS NULL OR container_size = '')
              AND (UPPER(notes) LIKE '%20FT%' OR UPPER(notes) LIKE '%20 FT%' OR UPPER(notes) LIKE '%20''%' OR UPPER(notes) LIKE '%20GP%');

            -- 4. Backfill from even-stack 40ft logical destination slots for all tasks
            UPDATE public.yard_tasks
            SET container_size = '40FT'
            WHERE (container_size IS NULL OR container_size = '')
              AND destination ~ '^[A-Za-z]+-[0-9]*[02468]-[A-Za-z]+';

            -- 5. Fix known gate-in 40FT containers if previously misclassified
            UPDATE public.yard_tasks
            SET container_size = '40FT'
            WHERE container_no ILIKE '%YMLU9000350%' AND (container_size IS NULL OR container_size = '' OR container_size = '20FT');

            -- 6. Update parking spots default max_tier to 4
            ALTER TABLE public.parking_spots ALTER COLUMN max_tier SET DEFAULT 4;
            UPDATE public.parking_spots SET max_tier = 4 WHERE max_tier = 3;

            -- 7. Add rule parking locations and bay/location names
            ALTER TABLE public.task_rules ADD COLUMN IF NOT EXISTS parking_locations_json TEXT DEFAULT '[]';
            ALTER TABLE public.task_rules ADD COLUMN IF NOT EXISTS parking_locations_by_block_json TEXT DEFAULT '{}';
            ALTER TABLE public.task_rules ADD COLUMN IF NOT EXISTS bay_name VARCHAR(100);
            ALTER TABLE public.task_rules ADD COLUMN IF NOT EXISTS parking_location_name VARCHAR(200);

            -- 8. Add cycle, container_type, and iso_code to yard_tasks
            ALTER TABLE public.yard_tasks ADD COLUMN IF NOT EXISTS cycle VARCHAR(50);
            ALTER TABLE public.yard_tasks ADD COLUMN IF NOT EXISTS container_type VARCHAR(50);
            ALTER TABLE public.yard_tasks ADD COLUMN IF NOT EXISTS iso_code VARCHAR(20);

            -- 8b. Add tier to yard_events
            ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS tier VARCHAR(20);

            -- 8c. Add task_id to yard_events for DROP event <-> task sync correlation
            ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS task_id VARCHAR(50);
            CREATE INDEX IF NOT EXISTS ix_yard_events_task_id ON public.yard_events(task_id);

            -- 8d. Add is_gate_out boolean column and active drop partial index to yard_events
            ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS is_gate_out BOOLEAN NOT NULL DEFAULT FALSE;

            -- 8e. Add machine and user audit attribution columns to yard_events
            ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS machine_id VARCHAR(100);
            ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS created_by_user_id UUID;
            ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS created_by VARCHAR(200);
            ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS updated_by_user_id UUID;
            ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS updated_by VARCHAR(200);
            ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS updated_at TIMESTAMPTZ;
            ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS completed_by VARCHAR(200);
            CREATE INDEX IF NOT EXISTS ix_yard_events_machine_id ON public.yard_events(machine_id);
            CREATE INDEX IF NOT EXISTS ix_yard_events_created_by_user_id ON public.yard_events(created_by_user_id);
            CREATE INDEX IF NOT EXISTS ix_yard_events_recent_active_drops
                ON public.yard_events(client_id, site_id, event_timestamp DESC, created_at DESC)
                WHERE event_status = 2 AND is_gate_out = FALSE;

            -- 8e. Yard Events list (GET /yard-events): a site's events, newest first, and their count
            CREATE INDEX IF NOT EXISTS ix_yard_events_site_time
                ON public.yard_events(client_id, site_id, event_timestamp DESC, created_at DESC);
            CREATE INDEX IF NOT EXISTS ix_yard_events_site_container
                ON public.yard_events(client_id, site_id, container_number);
            CREATE INDEX IF NOT EXISTS ix_yard_events_site_visit
                ON public.yard_events(client_id, site_id, visit_id);
            CREATE INDEX IF NOT EXISTS ix_yard_events_device_id
                ON public.yard_events(device_id);
            CREATE INDEX IF NOT EXISTS ix_yard_events_container_norm
                ON public.yard_events(client_id, site_id, UPPER(TRIM(REPLACE(container_number, ' ', ''))));
            CREATE INDEX IF NOT EXISTS ix_yard_tasks_site_deleted_created
                ON public.yard_tasks(client_id, site_id, created_at DESC, id DESC)
                WHERE is_deleted = FALSE;
            CREATE INDEX IF NOT EXISTS ix_yard_tasks_site_deleted_status_created
                ON public.yard_tasks(client_id, site_id, status, created_at DESC)
                WHERE is_deleted = FALSE;
            CREATE INDEX IF NOT EXISTS ix_container_placements_site_container_norm
                ON public.container_placements(client_id, site_id, UPPER(TRIM(REPLACE(container_number, ' ', ''))));
            CREATE INDEX IF NOT EXISTS ix_placement_cells_active_spot
                ON public.placement_cells(parking_spot_id)
                WHERE released_at IS NULL;
            ALTER TABLE public.yard_equipment ADD COLUMN IF NOT EXISTS current_location VARCHAR(100);

            -- Backfill cycle on yard_tasks if null
           -- 9. Create geofences table and seed Gate Out and Gate In
            CREATE TABLE IF NOT EXISTS public.geofences (
                id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
                client_id UUID,
                site_id UUID,
                name VARCHAR(100) NOT NULL,
                location_type VARCHAR(50) DEFAULT 'GATE',
                parent_name VARCHAR(100),
                capacity INT,
                latitude_1 DOUBLE PRECISION NOT NULL,
                longitude_1 DOUBLE PRECISION NOT NULL,
                latitude_2 DOUBLE PRECISION NOT NULL,
                longitude_2 DOUBLE PRECISION NOT NULL,
                latitude_3 DOUBLE PRECISION NOT NULL,
                longitude_3 DOUBLE PRECISION NOT NULL,
                latitude_4 DOUBLE PRECISION NOT NULL,
                longitude_4 DOUBLE PRECISION NOT NULL,
                center_latitude DOUBLE PRECISION,
                center_longitude DOUBLE PRECISION,
                circle_radius DOUBLE PRECISION,
                circle_center VARCHAR(100),
                boundary geometry(Polygon, 4326),
                center geometry(Point, 4326),
                created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
            );

            CREATE INDEX IF NOT EXISTS ix_geofences_client_site ON public.geofences(client_id, site_id);
            CREATE INDEX IF NOT EXISTS ix_geofences_name ON public.geofences(name);

            INSERT INTO public.geofences (
                name, location_type,
                latitude_1, longitude_1,
                latitude_2, longitude_2,
                latitude_3, longitude_3,
                latitude_4, longitude_4,
                center_latitude, center_longitude,
                boundary, center
            )
            SELECT
                'Gate out', 'GATE_OUT',
                18.903909829171198, 73.04647242400812,
                18.90391871055881,  73.04653277371095,
                18.90390729163179,  73.04653411481546,
                18.903899679013342, 73.04647242400812,
                18.903908877593786, 73.04650293413566,
                ST_SetSRID(ST_MakePolygon(ST_MakeLine(ARRAY[
                    ST_MakePoint(73.04647242400812, 18.903909829171198),
                    ST_MakePoint(73.04653277371095, 18.90391871055881),
                    ST_MakePoint(73.04653411481546, 18.90390729163179),
                    ST_MakePoint(73.04647242400812, 18.903899679013342),
                    ST_MakePoint(73.04647242400812, 18.903909829171198)
                ])), 4326),
                ST_SetSRID(ST_MakePoint(73.04650293413566, 18.903908877593786), 4326)
            WHERE NOT EXISTS (
                SELECT 1 FROM public.geofences WHERE LOWER(TRIM(name)) = 'gate out'
            );

            INSERT INTO public.geofences (
                name, location_type,
                latitude_1, longitude_1,
                latitude_2, longitude_2,
                latitude_3, longitude_3,
                latitude_4, longitude_4,
                center_latitude, center_longitude,
                boundary, center
            )
            SELECT
                'gate In', 'GATE_IN',
                18.90394154841049,  73.04662665102647,
                18.903951698565802, 73.04668297741578,
                18.90394154841049,  73.04668029520677,
                18.903937742102098, 73.04662396881746,
                18.90394313437222,  73.04665347311662,
                ST_SetSRID(ST_MakePolygon(ST_MakeLine(ARRAY[
                    ST_MakePoint(73.04662665102647, 18.90394154841049),
                    ST_MakePoint(73.04668297741578, 18.903951698565802),
                    ST_MakePoint(73.04668029520677, 18.90394154841049),
                    ST_MakePoint(73.04662396881746, 18.903937742102098),
                    ST_MakePoint(73.04662665102647, 18.90394154841049)
                ])), 4326),
                ST_SetSRID(ST_MakePoint(73.04665347311662, 18.90394313437222), 4326)
            WHERE NOT EXISTS (
                SELECT 1 FROM public.geofences WHERE LOWER(TRIM(name)) = 'gate in'
            );

            UPDATE public.geofences g
            SET client_id = p.client_id, site_id = p.site_id
            FROM (
                SELECT client_id, site_id FROM public.parking_spots LIMIT 1
            ) p
            WHERE g.client_id IS NULL AND p.client_id IS NOT NULL;

            -- 10. Create zone_categories and zones tables for Yard Map
            CREATE TABLE IF NOT EXISTS public.zone_categories (
                id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
                client_id UUID NOT NULL DEFAULT '00000000-0000-0000-0000-000000000000'::uuid,
                site_id UUID NOT NULL,
                category_code VARCHAR(20) NOT NULL,
                category_name VARCHAR(100) NOT NULL,
                description VARCHAR(500),
                color_hex VARCHAR(7),
                priority VARCHAR(20) NOT NULL DEFAULT 'Normal',
                status VARCHAR(20) NOT NULL DEFAULT 'Active',
                created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                created_by VARCHAR(150) NOT NULL DEFAULT '',
                updated_by VARCHAR(150) NOT NULL DEFAULT ''
            );

            CREATE INDEX IF NOT EXISTS ix_zone_categories_site ON public.zone_categories(site_id);
            CREATE UNIQUE INDEX IF NOT EXISTS uq_zone_categories_site_code
                ON public.zone_categories(site_id, UPPER(category_code));
            CREATE UNIQUE INDEX IF NOT EXISTS uq_zone_categories_site_name
                ON public.zone_categories(site_id, LOWER(category_name));

            CREATE TABLE IF NOT EXISTS public.zones (
                id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
                client_id UUID NOT NULL DEFAULT '00000000-0000-0000-0000-000000000000'::uuid,
                site_id UUID NOT NULL,
                zone_id VARCHAR(20) NOT NULL,
                zone_name VARCHAR(100) NOT NULL,
                category_id UUID NOT NULL REFERENCES public.zone_categories(id) ON DELETE RESTRICT,
                color_hex VARCHAR(7),
                blocks TEXT[] NOT NULL DEFAULT ARRAY[]::TEXT[],
                stacks INTEGER[] NOT NULL DEFAULT ARRAY[]::INTEGER[],
                status VARCHAR(20) NOT NULL DEFAULT 'Active',
                created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                created_by VARCHAR(150) NOT NULL DEFAULT '',
                updated_by VARCHAR(150) NOT NULL DEFAULT ''
            );

            CREATE INDEX IF NOT EXISTS ix_zones_site_category ON public.zones(site_id, category_id);
            CREATE UNIQUE INDEX IF NOT EXISTS uq_zones_site_zone_id
                ON public.zones(site_id, UPPER(zone_id));
            CREATE INDEX IF NOT EXISTS ix_zones_blocks_gin ON public.zones USING GIN (blocks);
        ");
    }
    catch (Exception ex)
    {
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
        logger.LogWarning(ex, "Could not run automatic schema initialization for task_rules and user_task_display_settings on startup.");
    }

    try
    {
        var db = scope.ServiceProvider.GetRequiredService<YardOpsDbContext>();
        await db.Database.ExecuteSqlRawAsync(@"
            -- 11. Add task planning/classification metadata columns and bulk upload audit table
            ALTER TABLE public.yard_tasks ADD COLUMN IF NOT EXISTS planned_start_time TIMESTAMPTZ;
            ALTER TABLE public.yard_tasks ADD COLUMN IF NOT EXISTS customer_reference VARCHAR(150);
            ALTER TABLE public.yard_tasks ADD COLUMN IF NOT EXISTS movement_category VARCHAR(100);
            ALTER TABLE public.yard_tasks ADD COLUMN IF NOT EXISTS special_handling VARCHAR(100);

            CREATE TABLE IF NOT EXISTS public.yard_task_bulk_uploads (
                id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
                client_id UUID NOT NULL,
                site_id UUID NOT NULL,
                file_name VARCHAR(255) NOT NULL,
                file_content TEXT,
                uploaded_by VARCHAR(150) NOT NULL,
                uploaded_at TIMESTAMPTZ NOT NULL,
                total_records INT NOT NULL DEFAULT 0,
                created_count INT NOT NULL DEFAULT 0,
                rejected_count INT NOT NULL DEFAULT 0,
                failed_count INT NOT NULL DEFAULT 0,
                created_tasks_json TEXT NOT NULL DEFAULT '[]',
                rejected_rows_json TEXT NOT NULL DEFAULT '[]',
                created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
            );

            CREATE INDEX IF NOT EXISTS ix_yard_task_bulk_uploads_client_site_uploaded
                ON public.yard_task_bulk_uploads(client_id, site_id, uploaded_at DESC);

            -- 12. Operator shifts, breaks, and task idempotency keys (Stacker Operator tablet backend)
            CREATE TABLE IF NOT EXISTS public.operator_shifts (
                id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
                client_id UUID NOT NULL,
                site_id UUID NOT NULL,
                user_id VARCHAR(150) NOT NULL,
                operator_id VARCHAR(100),
                operator_name VARCHAR(150),
                shift_date VARCHAR(20) NOT NULL,
                started_at TIMESTAMPTZ,
                ended_at TIMESTAMPTZ,
                created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
            );

            CREATE INDEX IF NOT EXISTS ix_operator_shifts_client_site_user_date
                ON public.operator_shifts(client_id, site_id, user_id, shift_date);

            CREATE TABLE IF NOT EXISTS public.operator_shift_breaks (
                id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
                shift_id UUID NOT NULL REFERENCES public.operator_shifts(id) ON DELETE CASCADE,
                start_at TIMESTAMPTZ NOT NULL,
                end_at TIMESTAMPTZ
            );

            CREATE INDEX IF NOT EXISTS ix_operator_shift_breaks_shift
                ON public.operator_shift_breaks(shift_id);

            CREATE TABLE IF NOT EXISTS public.task_idempotency_records (
                id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
                client_id UUID NOT NULL,
                site_id UUID NOT NULL,
                task_id VARCHAR(50) NOT NULL,
                operation VARCHAR(30) NOT NULL,
                idempotency_key VARCHAR(150) NOT NULL,
                response_json TEXT NOT NULL,
                created_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
            );

            CREATE UNIQUE INDEX IF NOT EXISTS uq_task_idempotency_records_key
                ON public.task_idempotency_records(client_id, site_id, task_id, operation, idempotency_key);

            -- 13. Site-scoped equipment master & equipment device/sensor health tracking
            DO $$
            DECLARE
                old_idx TEXT;
            BEGIN
                SELECT i.relname INTO old_idx
                FROM pg_class t
                JOIN pg_namespace n ON n.oid = t.relnamespace
                JOIN pg_index ix ON ix.indrelid = t.oid
                JOIN pg_class i ON i.oid = ix.indexrelid
                WHERE n.nspname = 'public'
                  AND t.relname = 'yard_equipment'
                  AND ix.indisunique = TRUE
                  AND array_length(ix.indkey, 1) = 2
                  AND (
                      SELECT string_agg(a.attname, ',' ORDER BY k.ord)
                      FROM unnest(ix.indkey) WITH ORDINALITY AS k(attnum, ord)
                      JOIN pg_attribute a ON a.attrelid = t.oid AND a.attnum = k.attnum
                  ) = 'client_id,equipment_id';

                IF old_idx IS NOT NULL THEN
                    EXECUTE format('DROP INDEX IF EXISTS public.%I', old_idx);
                END IF;
            END $$;

            CREATE UNIQUE INDEX IF NOT EXISTS uq_yard_equipment_client_site_equipment
                ON public.yard_equipment(client_id, site_id, equipment_id);

            CREATE TABLE IF NOT EXISTS public.yard_equipment_devices (
                id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
                client_id UUID NOT NULL,
                site_id UUID NOT NULL,
                equipment_pk UUID NOT NULL REFERENCES public.yard_equipment(id) ON DELETE CASCADE,
                equipment_id VARCHAR(50) NOT NULL,
                edge_device_id VARCHAR(100),
                is_active BOOLEAN NOT NULL DEFAULT TRUE,
                connectivity_status VARCHAR(30) NOT NULL DEFAULT 'UNKNOWN',
                last_heartbeat_at TIMESTAMPTZ,
                heartbeat_timeout_seconds INT NOT NULL DEFAULT 120,
                created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
            );
            CREATE UNIQUE INDEX IF NOT EXISTS uq_yard_equipment_devices_pk
                ON public.yard_equipment_devices(equipment_pk);
            CREATE UNIQUE INDEX IF NOT EXISTS uq_yard_equipment_devices_client_site_eq
                ON public.yard_equipment_devices(client_id, site_id, equipment_id);
            CREATE INDEX IF NOT EXISTS ix_yard_equipment_devices_edge
                ON public.yard_equipment_devices(client_id, site_id, edge_device_id);

            CREATE TABLE IF NOT EXISTS public.yard_equipment_sensors (
                id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
                client_id UUID NOT NULL,
                site_id UUID NOT NULL,
                equipment_pk UUID NOT NULL REFERENCES public.yard_equipment(id) ON DELETE CASCADE,
                equipment_id VARCHAR(50) NOT NULL,
                sensor_id VARCHAR(100) NOT NULL,
                sensor_type VARCHAR(60) NOT NULL,
                sensor_name VARCHAR(150) NOT NULL,
                ip_or_address VARCHAR(100),
                enabled BOOLEAN NOT NULL DEFAULT TRUE,
                is_critical BOOLEAN NOT NULL DEFAULT FALSE,
                status VARCHAR(30) NOT NULL DEFAULT 'UNKNOWN',
                status_reason VARCHAR(250),
                metrics_json TEXT,
                last_successful_check TIMESTAMPTZ,
                last_status_change_at TIMESTAMPTZ,
                last_heartbeat_at TIMESTAMPTZ,
                created_at TIMESTAMPTZ NOT NULL DEFAULT NOW(),
                updated_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
            );
            CREATE UNIQUE INDEX IF NOT EXISTS uq_yard_equipment_sensors_key
                ON public.yard_equipment_sensors(client_id, site_id, equipment_id, sensor_id);
            CREATE INDEX IF NOT EXISTS ix_yard_equipment_sensors_equipment
                ON public.yard_equipment_sensors(client_id, site_id, equipment_id);

            CREATE TABLE IF NOT EXISTS public.yard_equipment_sensor_events (
                id UUID PRIMARY KEY DEFAULT gen_random_uuid(),
                client_id UUID NOT NULL,
                site_id UUID NOT NULL,
                event_id VARCHAR(100) NOT NULL,
                equipment_id VARCHAR(50) NOT NULL,
                device_id VARCHAR(100) NOT NULL,
                total_sensors INT NOT NULL DEFAULT 0,
                sensors_on INT NOT NULL DEFAULT 0,
                sensors_off INT NOT NULL DEFAULT 0,
                sensors_json TEXT NOT NULL DEFAULT '[]',
                event_timestamp TIMESTAMPTZ NOT NULL,
                received_at TIMESTAMPTZ NOT NULL DEFAULT NOW()
            );
            CREATE UNIQUE INDEX IF NOT EXISTS uq_yard_equipment_sensor_events_event_id
                ON public.yard_equipment_sensor_events(client_id, site_id, event_id);
            CREATE INDEX IF NOT EXISTS ix_yard_equipment_sensor_events_equip_ts
                ON public.yard_equipment_sensor_events(client_id, site_id, equipment_id, event_timestamp DESC);
        ");
    }
    catch (Exception ex)
    {
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
        logger.LogWarning(ex, "Could not run automatic schema initialization for yard_task_bulk_uploads on startup.");
    }

    try
    {
        var db = scope.ServiceProvider.GetRequiredService<YardOpsDbContext>();
        {
            var gateOutReader = scope.ServiceProvider.GetService<CFS.YardOps.Application.Abstractions.IGateOutStatusReader>();
            var backfillLogger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
            if (gateOutReader is not null)
            {
                await CFS.YardOps.Application.YardEvents.YardEventGateOutHelper.BackfillExistingYardEventsAsync(
                    db,
                    gateOutReader,
                    backfillLogger,
                    CancellationToken.None);
            }
        }
    }
    catch (Exception ex)
    {
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
        logger.LogWarning(ex, "Could not run is_gate_out historical backfill on startup.");
    }
}

app.Run();

public partial class Program
{
    internal static void ConfigureEndpointSwaggerTags(EndpointDefinition ep)
    {
        var ns = ep.EndpointType.Namespace ?? string.Empty;
        var isYardOps = ns.Contains(".ParkingSpots") ||
                        ns.Contains(".YardEvents") ||
                        ns.Contains(".Queries") ||
                        ns.Contains(".Zones");

        if (isYardOps)
        {
            ep.Description(b => b.WithTags("YardOps"));
        }
        else if (ns.Contains(".Rules"))
        {
            ep.Description(b => b.WithTags("Rules"));
        }
        else if (ns.Contains(".Geofences"))
        {
            ep.Description(b => b.WithTags("YardOps"));
        }
        else if (ns.Contains(".Equipment") ||
                 (ep.EndpointTags?.Contains("Equipment", StringComparer.OrdinalIgnoreCase) ?? false))
        {
            ep.Description(b => b.WithTags("Equipment"));
        }
        else
        {
            ep.Description(b => b.WithTags("Task"));
        }
    }
}
