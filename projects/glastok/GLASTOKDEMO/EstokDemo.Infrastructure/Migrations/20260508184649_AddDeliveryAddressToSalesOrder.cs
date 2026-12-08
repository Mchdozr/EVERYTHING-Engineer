using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstokDemo.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddDeliveryAddressToSalesOrder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Yerel/önceki DB'lerde bu sütunlar zaten eklenmiş olabilir; tekrar ADD hataya düşer.
            migrationBuilder.Sql("""
                IF COL_LENGTH(N'dbo.Users', N'TelegramChatId') IS NULL
                    ALTER TABLE [Users] ADD [TelegramChatId] nvarchar(max) NULL;
                """);

            migrationBuilder.Sql("""
                IF COL_LENGTH(N'dbo.Users', N'TelegramNotificationsEnabled') IS NULL
                    ALTER TABLE [Users] ADD [TelegramNotificationsEnabled] bit NOT NULL CONSTRAINT [DF_Users_TelegramNotificationsEnabled] DEFAULT 0;
                """);

            migrationBuilder.Sql("""
                IF COL_LENGTH(N'dbo.SalesOrders', N'DeliveryAddress') IS NULL
                    ALTER TABLE [SalesOrders] ADD [DeliveryAddress] nvarchar(500) NULL;
                """);

            migrationBuilder.UpdateData(
                table: "Categories",
                keyColumn: "Id",
                keyValue: 1,
                column: "CreatedAt",
                value: new DateTime(2026, 5, 8, 18, 46, 48, 245, DateTimeKind.Utc).AddTicks(3676));

            migrationBuilder.UpdateData(
                table: "Categories",
                keyColumn: "Id",
                keyValue: 2,
                column: "CreatedAt",
                value: new DateTime(2026, 5, 8, 18, 46, 48, 245, DateTimeKind.Utc).AddTicks(3679));

            migrationBuilder.UpdateData(
                table: "Categories",
                keyColumn: "Id",
                keyValue: 3,
                column: "CreatedAt",
                value: new DateTime(2026, 5, 8, 18, 46, 48, 245, DateTimeKind.Utc).AddTicks(3681));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF COL_LENGTH(N'dbo.Users', N'TelegramChatId') IS NOT NULL
                    ALTER TABLE [Users] DROP COLUMN [TelegramChatId];
                """);

            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM sys.default_constraints WHERE parent_object_id = OBJECT_ID(N'dbo.Users') AND name = N'DF_Users_TelegramNotificationsEnabled')
                    ALTER TABLE [Users] DROP CONSTRAINT [DF_Users_TelegramNotificationsEnabled];
                IF COL_LENGTH(N'dbo.Users', N'TelegramNotificationsEnabled') IS NOT NULL
                    ALTER TABLE [Users] DROP COLUMN [TelegramNotificationsEnabled];
                """);

            migrationBuilder.Sql("""
                IF COL_LENGTH(N'dbo.SalesOrders', N'DeliveryAddress') IS NOT NULL
                    ALTER TABLE [SalesOrders] DROP COLUMN [DeliveryAddress];
                """);

            migrationBuilder.UpdateData(
                table: "Categories",
                keyColumn: "Id",
                keyValue: 1,
                column: "CreatedAt",
                value: new DateTime(2026, 5, 7, 13, 56, 53, 787, DateTimeKind.Utc).AddTicks(6876));

            migrationBuilder.UpdateData(
                table: "Categories",
                keyColumn: "Id",
                keyValue: 2,
                column: "CreatedAt",
                value: new DateTime(2026, 5, 7, 13, 56, 53, 787, DateTimeKind.Utc).AddTicks(6878));

            migrationBuilder.UpdateData(
                table: "Categories",
                keyColumn: "Id",
                keyValue: 3,
                column: "CreatedAt",
                value: new DateTime(2026, 5, 7, 13, 56, 53, 787, DateTimeKind.Utc).AddTicks(6880));
        }
    }
}
