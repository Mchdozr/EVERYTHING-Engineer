using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstokDemo.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class OptimizeHighVolumeReadIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (
                    SELECT 1 FROM sys.indexes
                    WHERE name = N'IX_StockMovements_MovementType'
                      AND object_id = OBJECT_ID(N'StockMovements'))
                    DROP INDEX [IX_StockMovements_MovementType] ON [StockMovements];
                """);

            migrationBuilder.DropIndex(
                name: "IX_SalesOrders_Status",
                table: "SalesOrders");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_UserId",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_Status",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "IX_EInvoiceOutbox_Status",
                table: "EInvoiceOutbox");

            migrationBuilder.DropIndex(
                name: "IX_Customers_IsActive",
                table: "Customers");

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_MovementType_Date",
                table: "StockMovements",
                columns: new[] { "MovementType", "Date" },
                descending: new[] { false, true })
                .Annotation("SqlServer:Include", new[] { "ProductId", "WarehouseId", "Quantity" });

            migrationBuilder.CreateIndex(
                name: "IX_SalesOrders_Status_CreatedAt",
                table: "SalesOrders",
                columns: new[] { "Status", "CreatedAt" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_UserId_CreatedAt",
                table: "Notifications",
                columns: new[] { "UserId", "CreatedAt" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_Status_CreatedAt",
                table: "Invoices",
                columns: new[] { "Status", "CreatedAt" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_EInvoiceOutbox_Status_NextRetryAt_CreatedAt",
                table: "EInvoiceOutbox",
                columns: new[] { "Status", "NextRetryAt", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Customers_IsActive_CreatedAt",
                table: "Customers",
                columns: new[] { "IsActive", "CreatedAt" },
                descending: new[] { false, true });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_StockMovements_MovementType_Date",
                table: "StockMovements");

            migrationBuilder.DropIndex(
                name: "IX_SalesOrders_Status_CreatedAt",
                table: "SalesOrders");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_UserId_CreatedAt",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_Invoices_Status_CreatedAt",
                table: "Invoices");

            migrationBuilder.DropIndex(
                name: "IX_EInvoiceOutbox_Status_NextRetryAt_CreatedAt",
                table: "EInvoiceOutbox");

            migrationBuilder.DropIndex(
                name: "IX_Customers_IsActive_CreatedAt",
                table: "Customers");

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_MovementType",
                table: "StockMovements",
                column: "MovementType");

            migrationBuilder.CreateIndex(
                name: "IX_SalesOrders_Status",
                table: "SalesOrders",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_UserId",
                table: "Notifications",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_Invoices_Status",
                table: "Invoices",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_EInvoiceOutbox_Status",
                table: "EInvoiceOutbox",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_Customers_IsActive",
                table: "Customers",
                column: "IsActive");
        }
    }
}
