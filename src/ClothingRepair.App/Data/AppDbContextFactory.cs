using System.IO;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ClothingRepair.App.Data;

public sealed class AppDbContextFactory : IDbContextFactory<AppDbContext>, IDesignTimeDbContextFactory<AppDbContext>
{
    public static string DatabasePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ClothingRepairCoursework", "clothing-repair.db");

    public AppDbContext CreateDbContext()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath)!);
        return CreateForPath(DatabasePath);
    }

    public AppDbContext CreateDbContext(string[] args)
    {
        var designTimePath = Path.Combine(Path.GetTempPath(), "clothing-repair-design-time.db");
        return CreateForPath(designTimePath);
    }

    private static AppDbContext CreateForPath(string path)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={path};Foreign Keys=True")
            .EnableDetailedErrors()
            .Options;
        return new AppDbContext(options);
    }
}
