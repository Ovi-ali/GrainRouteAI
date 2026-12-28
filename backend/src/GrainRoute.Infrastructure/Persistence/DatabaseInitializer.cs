using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GrainRoute.Infrastructure.Persistence;

public static class DatabaseInitializer
{
    /// <summary>
    /// Applies EF Core migrations. If the project has no migrations yet (fresh checkout before
    /// "dotnet ef migrations add InitialCreate"), it creates the schema from the model instead, and logs a warning.
    /// </summary>
    public static async Task InitializeAsync(AppDbContext db, ILogger logger, CancellationToken ct = default)
    {
        if (db.Database.GetMigrations().Any())
        {
            await db.Database.MigrateAsync(ct);
            return;
        }
        logger.LogWarning("No EF Core migrations found - creating the schema directly. Run 'dotnet ef migrations add InitialCreate' " +
                          "(see DEVELOPMENT_GUIDE.md) before production use.");
        await db.Database.EnsureCreatedAsync(ct);
    }
}
