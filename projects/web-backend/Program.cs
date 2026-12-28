using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using SlitsWebApi.Models;
using SlitsWebApi.Hubs;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// 1. Add PostgreSQL Database Configuration
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
builder.Services.AddHttpContextAccessor();
builder.Services.AddDbContext<SlitsDbContext>(options =>
    options.UseNpgsql(connectionString));

// 2. Add JWT Authentication
var jwtSecret = builder.Configuration["Jwt:Key"] ?? "super_secret_slits_key_2026_rfid_logistics_system_9999";
var key = Encoding.ASCII.GetBytes(jwtSecret);

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.RequireHttpsMetadata = false;
    options.SaveToken = true;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(key),
        ValidateIssuer = true,
        ValidIssuer = builder.Configuration["Jwt:Issuer"] ?? "SlitsIssuer",
        ValidateAudience = true,
        ValidAudience = builder.Configuration["Jwt:Audience"] ?? "SlitsAudience",
        ValidateLifetime = true,
        ClockSkew = TimeSpan.Zero
    };
});

// 3. Add CORS Configuration (Supports local Angular and mobile apps)
builder.Services.AddCors(options =>
{
    options.AddPolicy("CorsPolicy", policy =>
    {
        policy.AllowAnyHeader()
              .AllowAnyMethod()
              .SetIsOriginAllowed((host) => true) // Allow any origin for development
              .AllowCredentials();
    });
});

// 4. Add SignalR (WebSockets)
builder.Services.AddSignalR();

// 5. Add Controllers and format JSON output
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles;
        options.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
    });

builder.Services.AddSingleton<SlitsWebApi.Services.TridentDataStore>();
builder.Services.AddHostedService<SlitsWebApi.Services.ScanProcessor>();

// 5b. Add Swagger/OpenAPI support with JWT Authorization
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Trident One & SLITS Web API",
        Version = "v2",
        Description = "Unified Agro Logistics, Cold Chain WMS (Ported from GreaterWMS Python), Processing & Packhouse, Quality & Lab, and Vision AI Forklift API"
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter 'Bearer' followed by a space and then your JWT token in the text input below.\n\nExample: \"Bearer eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9...\""
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

// 6. Automatically ensure database exists and is seeded with roles and test users
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    try
    {
        var db = services.GetRequiredService<SlitsDbContext>();
        db.Database.EnsureCreated();
        Console.WriteLine("Database initialized and pre-seeded successfully.");

        try
        {
            db.Database.ExecuteSqlRaw("ALTER TABLE \"StripInventories\" ADD COLUMN IF NOT EXISTS \"Amount\" integer NOT NULL DEFAULT 0;");
        }
        catch { /* Ignore if exists */ }

        try
        {
            db.Database.ExecuteSqlRaw("ALTER TABLE \"RfidTags\" ADD COLUMN IF NOT EXISTS \"CurrentLocationId\" text NOT NULL DEFAULT '';");
        }
        catch { /* Ignore if exists */ }

        try
        {
            // Add ReaderType column and make location/reader optional for handheld readers
            db.Database.ExecuteSqlRaw("ALTER TABLE \"FixedReaderMappings\" ADD COLUMN IF NOT EXISTS \"ReaderType\" VARCHAR(50) NOT NULL DEFAULT 'Fixed';");
            db.Database.ExecuteSqlRaw("ALTER TABLE \"FixedReaderMappings\" ALTER COLUMN \"LocationCode\" DROP NOT NULL;");
            db.Database.ExecuteSqlRaw("ALTER TABLE \"FixedReaderMappings\" ALTER COLUMN \"ReaderId\" DROP NOT NULL;");
        }
        catch { /* Ignore if already updated */ }

        try
        {
            db.Database.ExecuteSqlRaw(@"
                CREATE TABLE IF NOT EXISTS ""FixedReaderMappings"" (
                    ""Id"" SERIAL PRIMARY KEY,
                    ""DeviceId"" VARCHAR(255) NOT NULL,
                    ""ReaderId"" VARCHAR(255),
                    ""LocationCode"" VARCHAR(255),
                    ""ReaderType"" VARCHAR(50) NOT NULL DEFAULT 'Fixed',
                    ""Description"" TEXT,
                    ""SiteId"" INTEGER NOT NULL
                );
            ");

            db.Database.ExecuteSqlRaw(@"
                CREATE TABLE IF NOT EXISTS ""RawReaderScans"" (
                    ""Id"" SERIAL PRIMARY KEY,
                    ""DeviceId"" VARCHAR(255) NOT NULL,
                    ""ReaderId"" VARCHAR(255) NOT NULL,
                    ""SiteId"" INTEGER NOT NULL,
                    ""ScanId"" UUID NOT NULL,
                    ""Epc"" VARCHAR(255) NOT NULL,
                    ""Rssi"" DOUBLE PRECISION NOT NULL,
                    ""ScanTimestamp"" TIMESTAMP WITH TIME ZONE NOT NULL,
                    ""Type"" VARCHAR(255),
                    ""IsProcessed"" BOOLEAN NOT NULL DEFAULT FALSE,
                    ""ProcessedAt"" TIMESTAMP WITH TIME ZONE,
                    ""CreatedAt"" TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT NOW()
                );
            ");
        }
        catch (Exception ex)
        {
            Console.WriteLine("Table creation raw SQL error: " + ex.Message);
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine("Database initialization error: " + ex.Message);
    }
}

// 7. Middlewares
app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "SLITS Web API v1");
    options.RoutePrefix = "swagger";
});

// Redirect root to Swagger UI for easy accessibility
app.MapGet("/", async context =>
{
    context.Response.Redirect("/swagger");
    await Task.CompletedTask;
});

app.UseRouting();
app.UseCors("CorsPolicy");

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHub<NotificationHub>("/hubs/notifications");

Console.WriteLine("SLITS Backend API is running...");
app.Run();
