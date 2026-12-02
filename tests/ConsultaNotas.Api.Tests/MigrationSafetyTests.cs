using System;
using System.IO;
using Xunit;

namespace ConsultaNotas.Api.Tests;

public sealed class MigrationSafetyTests
{
    [Fact]
    public void Initial_migration_contains_no_destructive_statements()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "apps", "api", "Migrations", "001_initial.sql");
        var sql = File.ReadAllText(Path.GetFullPath(path));
        Assert.DoesNotContain("DROP TABLE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("CREATE TABLE IF NOT EXISTS user_clients", sql, StringComparison.OrdinalIgnoreCase);
    }
}
