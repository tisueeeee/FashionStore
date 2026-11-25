using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FashionStore.Migrations
{
    /// <inheritdoc />
    public partial class AddStockReservation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ReservedQuantity",
                table: "ProductSkus",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReservationExpiresAt",
                table: "Orders",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ProductSkus_ReservedStock",
                table: "ProductSkus",
                sql: "[ReservedQuantity] >= 0 AND [ReservedQuantity] <= [StockQuantity]");

            migrationBuilder.CreateIndex(
                name: "IX_Orders_Status_ReservationExpiresAt",
                table: "Orders",
                columns: new[] { "Status", "ReservationExpiresAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Orders_Status_ReservationExpiresAt",
                table: "Orders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ProductSkus_ReservedStock",
                table: "ProductSkus");

            migrationBuilder.DropColumn(
                name: "ReservedQuantity",
                table: "ProductSkus");

            migrationBuilder.DropColumn(
                name: "ReservationExpiresAt",
                table: "Orders");
        }
    }
}

