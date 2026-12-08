using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstokDemo.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMissingSchemaElements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Use raw SQL with IF NOT EXISTS for idempotent migration
            // (handles partially applied state from previous broken migration)

            // Fix Categories index: change from simple unique to filtered unique
            migrationBuilder.Sql(@"
                IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Categories_Name' AND object_id = OBJECT_ID('Categories'))
                    DROP INDEX [IX_Categories_Name] ON [Categories];
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Categories_Name_Unique' AND object_id = OBJECT_ID('Categories'))
                    CREATE UNIQUE INDEX [IX_Categories_Name_Unique] ON [Categories] ([Name]) WHERE [IsActive] = 1;
            ");

            // Add missing columns (idempotent)
            migrationBuilder.Sql(@"
                IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Categories') AND name = 'UpdatedAt')
                    ALTER TABLE [Categories] ADD [UpdatedAt] datetime2 NULL;
            ");

            migrationBuilder.Sql(@"
                IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Users') AND name = 'UpdatedAt')
                    ALTER TABLE [Users] ADD [UpdatedAt] datetime2 NULL;
            ");

            migrationBuilder.Sql(@"
                IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('Products') AND name = 'RowVersion')
                    ALTER TABLE [Products] ADD [RowVersion] rowversion NULL;
            ");

            migrationBuilder.Sql(@"
                IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('StockLevels') AND name = 'RowVersion')
                    ALTER TABLE [StockLevels] ADD [RowVersion] rowversion NULL;
            ");

            // Add DestinationWarehouseId to StockMovements (idempotent)
            migrationBuilder.Sql(@"
                IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('StockMovements') AND name = 'DestinationWarehouseId')
                    ALTER TABLE [StockMovements] ADD [DestinationWarehouseId] int NULL;
            ");

            migrationBuilder.Sql(@"
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_StockMovements_DestinationWarehouseId' AND object_id = OBJECT_ID('StockMovements'))
                    CREATE INDEX [IX_StockMovements_DestinationWarehouseId] ON [StockMovements] ([DestinationWarehouseId]);
            ");

            migrationBuilder.Sql(@"
                IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_StockMovements_Warehouses_DestinationWarehouseId')
                    ALTER TABLE [StockMovements] ADD CONSTRAINT [FK_StockMovements_Warehouses_DestinationWarehouseId]
                        FOREIGN KEY ([DestinationWarehouseId]) REFERENCES [Warehouses] ([Id]) ON DELETE NO ACTION;
            ");

            // Create AuditLogs table (idempotent)
            migrationBuilder.Sql(@"
                IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'AuditLogs')
                BEGIN
                    CREATE TABLE [AuditLogs] (
                        [Id] int NOT NULL IDENTITY,
                        [ActionType] int NOT NULL,
                        [EntityType] nvarchar(100) NOT NULL,
                        [EntityId] int NULL,
                        [EntityDescription] nvarchar(500) NULL,
                        [Username] nvarchar(100) NOT NULL,
                        [UserId] int NULL,
                        [IpAddress] nvarchar(45) NULL,
                        [Reason] nvarchar(1000) NULL,
                        [Details] nvarchar(max) NULL,
                        [Timestamp] datetime2 NOT NULL,
                        CONSTRAINT [PK_AuditLogs] PRIMARY KEY ([Id])
                    );
                    CREATE INDEX [IX_AuditLogs_Timestamp] ON [AuditLogs] ([Timestamp]);
                    CREATE INDEX [IX_AuditLogs_Username] ON [AuditLogs] ([Username]);
                    CREATE INDEX [IX_AuditLogs_Entity] ON [AuditLogs] ([EntityType], [EntityId]);
                    CREATE INDEX [IX_AuditLogs_ActionType] ON [AuditLogs] ([ActionType]);
                END
            ");

            // Create RefreshTokens table (idempotent)
            migrationBuilder.Sql(@"
                IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'RefreshTokens')
                BEGIN
                    CREATE TABLE [RefreshTokens] (
                        [Id] int NOT NULL IDENTITY,
                        [Token] nvarchar(128) NOT NULL,
                        [UserId] int NOT NULL,
                        [CreatedAt] datetime2 NOT NULL,
                        [ExpiresAt] datetime2 NOT NULL,
                        [RevokedAt] datetime2 NULL,
                        [ReplacedByToken] nvarchar(128) NULL,
                        [RevokedReason] nvarchar(500) NULL,
                        [CreatedByIp] nvarchar(45) NULL,
                        [RevokedByIp] nvarchar(45) NULL,
                        CONSTRAINT [PK_RefreshTokens] PRIMARY KEY ([Id]),
                        CONSTRAINT [FK_RefreshTokens_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
                    );
                    CREATE UNIQUE INDEX [IX_RefreshTokens_Token] ON [RefreshTokens] ([Token]);
                    CREATE INDEX [IX_RefreshTokens_UserId] ON [RefreshTokens] ([UserId]);
                    CREATE INDEX [IX_RefreshTokens_ExpiresAt] ON [RefreshTokens] ([ExpiresAt]);
                END
            ");

            // Add performance indexes (idempotent)
            migrationBuilder.Sql(@"
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Products_IsActive' AND object_id = OBJECT_ID('Products'))
                    CREATE INDEX [IX_Products_IsActive] ON [Products] ([IsActive]);
            ");

            migrationBuilder.Sql(@"
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_StockLevels_Quantity' AND object_id = OBJECT_ID('StockLevels'))
                    CREATE INDEX [IX_StockLevels_Quantity] ON [StockLevels] ([Quantity]);
            ");

            // Fix StockLevel FK behavior: change from Cascade to Restrict
            migrationBuilder.Sql(@"
                IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_StockLevels_Products_ProductId' AND delete_referential_action = 1)
                BEGIN
                    ALTER TABLE [StockLevels] DROP CONSTRAINT [FK_StockLevels_Products_ProductId];
                    ALTER TABLE [StockLevels] ADD CONSTRAINT [FK_StockLevels_Products_ProductId]
                        FOREIGN KEY ([ProductId]) REFERENCES [Products] ([Id]) ON DELETE NO ACTION;
                END
            ");

            migrationBuilder.Sql(@"
                IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE name = 'FK_StockLevels_Warehouses_WarehouseId' AND delete_referential_action = 1)
                BEGIN
                    ALTER TABLE [StockLevels] DROP CONSTRAINT [FK_StockLevels_Warehouses_WarehouseId];
                    ALTER TABLE [StockLevels] ADD CONSTRAINT [FK_StockLevels_Warehouses_WarehouseId]
                        FOREIGN KEY ([WarehouseId]) REFERENCES [Warehouses] ([Id]) ON DELETE NO ACTION;
                END
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AuditLogs");

            migrationBuilder.DropTable(
                name: "RefreshTokens");

            migrationBuilder.DropForeignKey(
                name: "FK_StockMovements_Warehouses_DestinationWarehouseId",
                table: "StockMovements");

            migrationBuilder.DropIndex(
                name: "IX_StockMovements_DestinationWarehouseId",
                table: "StockMovements");

            migrationBuilder.DropColumn(
                name: "DestinationWarehouseId",
                table: "StockMovements");

            migrationBuilder.DropIndex(
                name: "IX_Products_IsActive",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_StockLevels_Quantity",
                table: "StockLevels");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "StockLevels");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "Categories");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "Users");

            // Restore Categories index
            migrationBuilder.DropIndex(
                name: "IX_Categories_Name_Unique",
                table: "Categories");

            migrationBuilder.CreateIndex(
                name: "IX_Categories_Name",
                table: "Categories",
                column: "Name",
                unique: true);

            // Restore StockLevel FK behavior to Cascade
            migrationBuilder.DropForeignKey(
                name: "FK_StockLevels_Products_ProductId",
                table: "StockLevels");

            migrationBuilder.DropForeignKey(
                name: "FK_StockLevels_Warehouses_WarehouseId",
                table: "StockLevels");

            migrationBuilder.AddForeignKey(
                name: "FK_StockLevels_Products_ProductId",
                table: "StockLevels",
                column: "ProductId",
                principalTable: "Products",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_StockLevels_Warehouses_WarehouseId",
                table: "StockLevels",
                column: "WarehouseId",
                principalTable: "Warehouses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
