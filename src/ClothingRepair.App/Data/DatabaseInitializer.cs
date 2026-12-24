using ClothingRepair.App.Domain;
using Microsoft.EntityFrameworkCore;

namespace ClothingRepair.App.Data;

public static class DatabaseInitializer
{
    public static async Task InitializeAsync(IDbContextFactory<AppDbContext> factory)
    {
        await using var db = await factory.CreateDbContextAsync();
        await db.Database.MigrateAsync();

        // Keep an administrator available even when masters were added before first launch.
        if (!await db.UserAccounts.AnyAsync(x => x.UserName == "admin"))
        {
            db.UserAccounts.Add(new UserAccount
            {
                UserName = "admin",
                Password = "Admin123!",
                Role = UserRole.Administrator,
                MustChangePassword = false,
                IsActive = true
            });
        }

        if (!await db.Services.AnyAsync())
        {
            db.Services.AddRange(
                new RepairService { Name = "Подшить брюки", Description = "Подшив низа брюк", BasePrice = 800m },
                new RepairService { Name = "Замена молнии", Description = "Стоимость зависит от изделия", BasePrice = 1500m },
                new RepairService { Name = "Подгонка по фигуре", Description = "Корректировка посадки изделия", BasePrice = 1200m });
        }

        await db.SaveChangesAsync();
    }
}
