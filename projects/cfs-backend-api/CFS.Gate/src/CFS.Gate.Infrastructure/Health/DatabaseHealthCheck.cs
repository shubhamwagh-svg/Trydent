using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using CFS.Gate.Infrastructure.Data;

namespace CFS.Gate.Infrastructure.Health;
public sealed class DatabaseHealthCheck(GateDbContext db):IHealthCheck{public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context,CancellationToken ct=default)=>await db.Database.CanConnectAsync(ct)?HealthCheckResult.Healthy("PostgreSQL is reachable."):HealthCheckResult.Unhealthy("PostgreSQL is not reachable.");}
