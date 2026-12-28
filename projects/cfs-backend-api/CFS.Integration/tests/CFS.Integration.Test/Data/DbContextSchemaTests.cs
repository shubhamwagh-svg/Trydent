using CFS.Integration.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CFS.Integration.Test.Data;

public sealed class DbContextSchemaTests
{
    [Fact]
    public void Default_schema_is_public()
    {
        var options = new DbContextOptionsBuilder<IntegrationDbContext>()
            .UseNpgsql("Host=localhost;Database=test;Username=postgres;Password=password")
            .Options;

        using var db = new IntegrationDbContext(options);
        var defaultSchema = db.Model.GetDefaultSchema();

        Assert.Equal("public", defaultSchema);

        foreach (var entity in db.Model.GetEntityTypes())
        {
            var schema = entity.GetSchema() ?? defaultSchema;
            Assert.Equal("public", schema);
        }
    }
}
