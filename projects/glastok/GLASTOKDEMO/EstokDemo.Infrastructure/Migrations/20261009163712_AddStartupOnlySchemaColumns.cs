using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstokDemo.Infrastructure.Migrations
{
    /// <summary>
    /// Model snapshot'ında olan ama hiçbir migration'ın oluşturmadığı kolonlar: bunları yalnızca
    /// Program.cs EnsureSchemaUpdatesAsync açılışta ekliyordu; temiz veritabanına yalnız migration
    /// uygulanınca (dotnet ef database update, MigrateAsync) şema eksik kalıyordu. Mevcut
    /// veritabanlarında kolonlar zaten olduğu için ekleme idempotent.
    /// </summary>
    public partial class AddStartupOnlySchemaColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[Users]') AND name = 'PermissionsJson')
                    ALTER TABLE [Users] ADD [PermissionsJson] nvarchar(max) NULL;
                IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[Users]') AND name = 'LastLoginAt')
                    ALTER TABLE [Users] ADD [LastLoginAt] datetime2 NULL;
                IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[StockMovements]') AND name = 'CreatedByUsername')
                    ALTER TABLE [StockMovements] ADD [CreatedByUsername] nvarchar(100) NULL;
                IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[StockMovements]') AND name = 'IpAddress')
                    ALTER TABLE [StockMovements] ADD [IpAddress] nvarchar(50) NULL;
                IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[SalesOrders]') AND name = 'FulfillmentStatus')
                    ALTER TABLE [SalesOrders] ADD [FulfillmentStatus] int NOT NULL
                        CONSTRAINT [DF_SalesOrders_FulfillmentStatus] DEFAULT ((0));
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Bilerek boş: kolonlar bu migration'dan önce de (açılış SQL'iyle) vardı; geri almak veri siler.
        }
    }
}
