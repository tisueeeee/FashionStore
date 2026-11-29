using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FashionStore.Migrations
{
    /// <inheritdoc />
    public partial class AddVendorApprovalAndSsmDocs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Vendors_AspNetUsers_UserId",
                table: "Vendors");

            migrationBuilder.AddColumn<string>(
                name: "AdminNotes",
                table: "Vendors",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "BusinessRegistrationName",
                table: "Vendors",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReviewedAt",
                table: "Vendors",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReviewedByAdminId",
                table: "Vendors",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SsmDocumentPath",
                table: "Vendors",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SsmNumber",
                table: "Vendors",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Vendors_ReviewedByAdminId",
                table: "Vendors",
                column: "ReviewedByAdminId");

            migrationBuilder.AddForeignKey(
                name: "FK_Vendors_AspNetUsers_ReviewedByAdminId",
                table: "Vendors",
                column: "ReviewedByAdminId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Vendors_AspNetUsers_UserId",
                table: "Vendors",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Vendors_AspNetUsers_ReviewedByAdminId",
                table: "Vendors");

            migrationBuilder.DropForeignKey(
                name: "FK_Vendors_AspNetUsers_UserId",
                table: "Vendors");

            migrationBuilder.DropIndex(
                name: "IX_Vendors_ReviewedByAdminId",
                table: "Vendors");

            migrationBuilder.DropColumn(
                name: "AdminNotes",
                table: "Vendors");

            migrationBuilder.DropColumn(
                name: "BusinessRegistrationName",
                table: "Vendors");

            migrationBuilder.DropColumn(
                name: "ReviewedAt",
                table: "Vendors");

            migrationBuilder.DropColumn(
                name: "ReviewedByAdminId",
                table: "Vendors");

            migrationBuilder.DropColumn(
                name: "SsmDocumentPath",
                table: "Vendors");

            migrationBuilder.DropColumn(
                name: "SsmNumber",
                table: "Vendors");

            migrationBuilder.AddForeignKey(
                name: "FK_Vendors_AspNetUsers_UserId",
                table: "Vendors",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
