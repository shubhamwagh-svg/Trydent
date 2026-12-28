using CFS.YardOps.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CFS.YardOps.Test;

[CollectionDefinition("LiveDb", DisableParallelization = true)]
public sealed class LiveDbTestCollection : ICollectionFixture<LiveYardEventsSchemaFixture>;

public sealed class LiveYardEventsSchemaFixture : IAsyncLifetime
{
    private const string ConnectionString =
        "Host=pg-cfs-dev-ci-01.postgres.database.azure.com;Port=5432;Database=cfs_yardops;Username=cfs_pg_admin;Password=ProsApp@Pcmc#2109;SSL Mode=Require";

    public async Task InitializeAsync()
    {
        var options = new DbContextOptionsBuilder<YardOpsDbContext>()
            .UseNpgsql(ConnectionString, o => o.UseNetTopologySuite())
            .Options;

        await using var db = new YardOpsDbContext(options);
        bool canConnect;
        try
        {
            canConnect = await db.Database.CanConnectAsync();
        }
        catch
        {
            return;
        }

        if (!canConnect)
        {
            return;
        }

        await db.Database.ExecuteSqlRawAsync(@"
            ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS sensors_json text;
            ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS tier VARCHAR(20);
            ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS task_id VARCHAR(50);
            CREATE INDEX IF NOT EXISTS ix_yard_events_task_id ON public.yard_events(task_id);
            ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS is_gate_out BOOLEAN NOT NULL DEFAULT FALSE;
            ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS machine_id VARCHAR(100);
            ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS created_by_user_id UUID;
            ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS created_by VARCHAR(200);
            ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS updated_by_user_id UUID;
            ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS updated_by VARCHAR(200);
            ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS updated_at TIMESTAMPTZ;
            ALTER TABLE public.yard_events ADD COLUMN IF NOT EXISTS completed_by VARCHAR(200);
            CREATE INDEX IF NOT EXISTS ix_yard_events_machine_id ON public.yard_events(machine_id);
            CREATE INDEX IF NOT EXISTS ix_yard_events_created_by_user_id ON public.yard_events(created_by_user_id);
            CREATE INDEX IF NOT EXISTS ix_yard_events_site_container ON public.yard_events(client_id, site_id, container_number);
            CREATE INDEX IF NOT EXISTS ix_yard_events_site_visit ON public.yard_events(client_id, site_id, visit_id);
            CREATE INDEX IF NOT EXISTS ix_yard_events_device_id ON public.yard_events(device_id);
            CREATE INDEX IF NOT EXISTS ix_yard_events_container_norm ON public.yard_events(client_id, site_id, UPPER(TRIM(REPLACE(container_number, ' ', ''))));
            ALTER TABLE public.yard_equipment ADD COLUMN IF NOT EXISTS current_location VARCHAR(100);
        ");
    }

    public Task DisposeAsync() => Task.CompletedTask;
}
