using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RepairTwin.Data.Migrations
{
    /// <inheritdoc />
    public partial class ConfigureStockReorderThreshold : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ReorderThreshold",
                table: "StockParts",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReorderThreshold",
                table: "StockParts");
        }
    }
}
