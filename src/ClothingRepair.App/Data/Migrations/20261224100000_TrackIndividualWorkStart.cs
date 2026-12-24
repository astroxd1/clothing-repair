using Microsoft.EntityFrameworkCore.Migrations;

namespace ClothingRepair.App.Data.Migrations;

public sealed partial class TrackIndividualWorkStart : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsStarted",
            table: "OrderServiceLines",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);

        // Existing unfinished lines had only an order-level status, so their start cannot be inferred.
        migrationBuilder.Sql("UPDATE \"OrderServiceLines\" SET \"IsStarted\" = 1 WHERE \"IsCompleted\" = 1;");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "IsStarted", table: "OrderServiceLines");
    }
}
