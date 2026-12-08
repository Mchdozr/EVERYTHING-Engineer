using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstokDemo.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddInvoicePartySnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BuyerSnapshotJson",
                table: "Invoices",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SellerSnapshotJson",
                table: "Invoices",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BuyerSnapshotJson",
                table: "Invoices");

            migrationBuilder.DropColumn(
                name: "SellerSnapshotJson",
                table: "Invoices");
        }
    }
}
