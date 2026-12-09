using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RepairTwin.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRepairNote : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RepairNote",
                table: "ServiceRequests",
                type: "TEXT",
                maxLength: 2000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RepairNote",
                table: "ServiceRequests");
        }
    }
}
