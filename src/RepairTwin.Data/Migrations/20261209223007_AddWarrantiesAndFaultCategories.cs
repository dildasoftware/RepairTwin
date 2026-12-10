using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RepairTwin.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddWarrantiesAndFaultCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Category",
                table: "WorkOrders",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ServiceWarranties",
                columns: table => new
                {
                    ServiceRequestId = table.Column<int>(type: "INTEGER", nullable: false),
                    StartsOn = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    EndsOn = table.Column<DateOnly>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServiceWarranties", x => x.ServiceRequestId);
                    table.ForeignKey(
                        name: "FK_ServiceWarranties_ServiceRequests_ServiceRequestId",
                        column: x => x.ServiceRequestId,
                        principalTable: "ServiceRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WarrantyReturns",
                columns: table => new
                {
                    ServiceRequestId = table.Column<int>(type: "INTEGER", nullable: false),
                    OriginalServiceRequestId = table.Column<int>(type: "INTEGER", nullable: false),
                    Note = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WarrantyReturns", x => x.ServiceRequestId);
                    table.ForeignKey(
                        name: "FK_WarrantyReturns_ServiceRequests_ServiceRequestId",
                        column: x => x.ServiceRequestId,
                        principalTable: "ServiceRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WarrantyReturns_ServiceWarranties_OriginalServiceRequestId",
                        column: x => x.OriginalServiceRequestId,
                        principalTable: "ServiceWarranties",
                        principalColumn: "ServiceRequestId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WarrantyReturns_OriginalServiceRequestId",
                table: "WarrantyReturns",
                column: "OriginalServiceRequestId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WarrantyReturns");

            migrationBuilder.DropTable(
                name: "ServiceWarranties");

            migrationBuilder.DropColumn(
                name: "Category",
                table: "WorkOrders");
        }
    }
}
