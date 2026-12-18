using Docsum.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Docsum.IntegrationTests;

[Collection(DatabaseCollection.Name)]
public class DatabaseSchemaTests(PostgresContainer postgres) : IAsyncLifetime
{
    private DocsumApp _app = null!;

    public async Task InitializeAsync() => _app = await DocsumApp.StartAsync(postgres);
    public async Task DisposeAsync() => await _app.DisposeAsync();

    [Fact]
    public async Task AllMigrations_ApplyToAnEmptyPostgresDatabase()
    {
        await using var db = _app.CreateDbContext();

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Equal(db.Database.GetMigrations(), await db.Database.GetAppliedMigrationsAsync());
    }

    [Fact]
    public async Task EntityModel_HasNoChangesMissingAMigration()
    {
        await using var db = _app.CreateDbContext();

        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task App_StartsAndAnswers()
    {
        var browser = _app.CreateBrowser();

        var response = await browser.GetAsync("/api/auth/providers");

        response.EnsureSuccessStatusCode();
        Assert.Contains("\"google\":false", await response.Content.ReadAsStringAsync());
    }
}
