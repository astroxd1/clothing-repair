using ClothingRepair.App.Data;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ClothingRepair.App.Data.Migrations;

public sealed partial class PlainTextPasswords : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Password", table: "UserAccounts", type: "TEXT", maxLength: 128, nullable: true);

        // Existing hashes cannot be converted back to their original passwords.
        migrationBuilder.Sql("UPDATE UserAccounts SET Password = CASE WHEN Role = 0 THEN 'Admin123!' ELSE 'Master123!' END;");
        migrationBuilder.Sql("UPDATE UserAccounts SET MustChangePassword = CASE WHEN Role = 0 THEN 0 ELSE 1 END;");

        migrationBuilder.AlterColumn<string>(
            name: "Password", table: "UserAccounts", type: "TEXT", maxLength: 128, nullable: false,
            oldClrType: typeof(string), oldType: "TEXT", oldMaxLength: 128, oldNullable: true);

        migrationBuilder.DropColumn(name: "PasswordHash", table: "UserAccounts");
        migrationBuilder.DropColumn(name: "PasswordSalt", table: "UserAccounts");
        migrationBuilder.DropColumn(name: "PasswordIterations", table: "UserAccounts");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "PasswordHash", table: "UserAccounts", type: "TEXT", maxLength: 128, nullable: false, defaultValue: string.Empty);
        migrationBuilder.AddColumn<string>(
            name: "PasswordSalt", table: "UserAccounts", type: "TEXT", maxLength: 64, nullable: false, defaultValue: string.Empty);
        migrationBuilder.AddColumn<int>(
            name: "PasswordIterations", table: "UserAccounts", type: "INTEGER", nullable: false, defaultValue: 310000);
        migrationBuilder.DropColumn(name: "Password", table: "UserAccounts");
    }
}
