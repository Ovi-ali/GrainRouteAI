using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using GrainRoute.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GrainRoute.Tests.Integration;

/// <summary>
/// Runs the real API against a real PostgreSQL + PostGIS test database (recreated for every test run).
/// Connection string: env GRAINROUTE_TEST_DB, default localhost/grainroute_test.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static string ConnectionString =>
        Environment.GetEnvironmentVariable("GRAINROUTE_TEST_DB")
        ?? "Host=localhost;Port=5432;Database=grainroute_test;Username=grainroute;Password=grainroute_dev";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // UseSetting values are visible while Program.cs builds the app (unlike late configuration callbacks).
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", ConnectionString);
        builder.UseSetting("Jwt:SigningKey", "test-signing-key-0123456789-abcdefghijklmnop");
        builder.UseSetting("Database:MigrateOnStartup", "false");
        builder.UseSetting("Seed:DemoData", "false");
        builder.UseSetting("Simulation:EnableSimulatedProvider", "false");
    }

    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureDeletedAsync();
        await DatabaseInitializer.InitializeAsync(db, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
        await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>().SeedAsync();
    }

    Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;

    public async Task<HttpClient> LoginAsync(string email, string password = DemoDataSeeder.DemoPassword)
    {
        var client = CreateClient();
        var resp = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadFromJsonAsync<JsonElement>(Json);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("token").GetString());
        return client;
    }
}

[CollectionDefinition("api")]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>;
