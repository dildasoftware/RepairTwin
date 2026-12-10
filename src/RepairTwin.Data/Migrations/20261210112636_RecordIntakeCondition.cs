using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RepairTwin.Data.Migrations
{
    /// <inheritdoc />
    public partial class RecordIntakeCondition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "IntakeConditions",
                columns: table => new
                {
                    ServiceRequestId = table.Column<int>(type: "INTEGER", nullable: false),
                    Appearance = table.Column<int>(type: "INTEGER", nullable: false),
                    Accessories = table.Column<string>(type: "TEXT", maxLength: 300, nullable: true),
                    Note = table.Column<string>(type: "TEXT", maxLength: 700, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IntakeConditions", x => x.ServiceRequestId);
                    table.ForeignKey(
                        name: "FK_IntakeConditions_ServiceRequests_ServiceRequestId",
                        column: x => x.ServiceRequestId,
                        principalTable: "ServiceRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IntakeConditions");
        }
    }
}
