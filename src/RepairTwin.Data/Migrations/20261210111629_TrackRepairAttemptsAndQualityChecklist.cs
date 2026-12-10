using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RepairTwin.Data.Migrations
{
    /// <inheritdoc />
    public partial class TrackRepairAttemptsAndQualityChecklist : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RepairNote",
                table: "ServiceStatusChanges",
                type: "TEXT",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RepairStatusChangeId",
                table: "QualityChecks",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE ServiceStatusChanges AS change
                SET RepairNote = (SELECT request.RepairNote FROM ServiceRequests AS request WHERE request.Id = change.ServiceRequestId)
                WHERE change.Status = 3;

                UPDATE QualityChecks AS checkRow
                SET RepairStatusChangeId = (
                    SELECT change.Id FROM ServiceStatusChanges AS change
                    WHERE change.ServiceRequestId = checkRow.ServiceRequestId AND change.Status = 3
                    ORDER BY change.Id DESC LIMIT 1
                );
                """);

            migrationBuilder.CreateTable(
                name: "QualityCheckItems",
                columns: table => new
                {
                    QualityCheckId = table.Column<int>(type: "INTEGER", nullable: false),
                    Kind = table.Column<int>(type: "INTEGER", nullable: false),
                    Label = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    Passed = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QualityCheckItems", x => new { x.QualityCheckId, x.Kind });
                    table.ForeignKey(
                        name: "FK_QualityCheckItems_QualityChecks_QualityCheckId",
                        column: x => x.QualityCheckId,
                        principalTable: "QualityChecks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_QualityChecks_RepairStatusChangeId",
                table: "QualityChecks",
                column: "RepairStatusChangeId");

            migrationBuilder.AddForeignKey(
                name: "FK_QualityChecks_ServiceStatusChanges_RepairStatusChangeId",
                table: "QualityChecks",
                column: "RepairStatusChangeId",
                principalTable: "ServiceStatusChanges",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_QualityChecks_ServiceStatusChanges_RepairStatusChangeId",
                table: "QualityChecks");

            migrationBuilder.DropTable(
                name: "QualityCheckItems");

            migrationBuilder.DropIndex(
                name: "IX_QualityChecks_RepairStatusChangeId",
                table: "QualityChecks");

            migrationBuilder.DropColumn(
                name: "RepairNote",
                table: "ServiceStatusChanges");

            migrationBuilder.DropColumn(
                name: "RepairStatusChangeId",
                table: "QualityChecks");
        }
    }
}
