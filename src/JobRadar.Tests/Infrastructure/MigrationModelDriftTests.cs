using JobRadar.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

namespace JobRadar.Tests.Infrastructure;

public sealed class MigrationModelDriftTests
{
    [Fact]
    public void AppDbContext_WithNpgsqlRelationalModel_HasZeroPendingModelChanges()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=jobradar_drift_check;Username=postgres;Password=postgres")
            .Options;

        using var db = new AppDbContext(options);

        var migrations = db.Database.GetMigrations().ToList();
        Assert.Contains("20261124120000_AddCareerProfilesAndApplications", migrations);

        var differ = db.GetService<IMigrationsModelDiffer>();
        var migrationsAssembly = db.GetService<IMigrationsAssembly>();
        var modelInitializer = db.GetService<IModelRuntimeInitializer>();

        Assert.NotNull(migrationsAssembly.ModelSnapshot);
        var snapshotModel = modelInitializer.Initialize(migrationsAssembly.ModelSnapshot!.Model);
        var designTimeModel = db.GetService<IDesignTimeModel>().Model;

        var diffs = differ.GetDifferences(snapshotModel.GetRelationalModel(), designTimeModel.GetRelationalModel());
        Assert.Empty(diffs);
        Assert.False(db.Database.HasPendingModelChanges());
    }
}
