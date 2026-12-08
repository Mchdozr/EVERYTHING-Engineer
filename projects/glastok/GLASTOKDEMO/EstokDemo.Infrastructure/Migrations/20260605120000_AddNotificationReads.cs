using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstokDemo.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddNotificationReads : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Audit High #3: per-user read state for broadcast notifications.
            // Idempotent raw SQL (IF NOT EXISTS) following the AddMissingSchemaElements precedent.
            // Rationale: in Development both ApplyMigrationsAsync (this migration) and
            // EnsureSchemaUpdatesAsync run on boot; the latter also creates this table with the
            // same IF NOT EXISTS guard, so an idempotent migration avoids a double-CREATE clash.
            // In Production migrations are NOT auto-applied; EnsureSchemaUpdatesAsync is the
            // actual prod create. Both use identical DDL.
            //
            // FK_NotificationReads_Users_UserId uses ON DELETE NO ACTION to avoid SQL Server
            // "may cause cycles or multiple cascade paths" (NotificationReads -> Notifications
            // -> Users would form a second cascade path).
            migrationBuilder.Sql(@"
                IF OBJECT_ID(N'[dbo].[NotificationReads]', N'U') IS NULL
                BEGIN
                    CREATE TABLE [dbo].[NotificationReads] (
                        [Id] int NOT NULL IDENTITY,
                        [NotificationId] int NOT NULL,
                        [UserId] int NOT NULL,
                        [ReadAt] datetime2 NOT NULL,
                        CONSTRAINT [PK_NotificationReads] PRIMARY KEY ([Id]),
                        CONSTRAINT [FK_NotificationReads_Notifications_NotificationId] FOREIGN KEY ([NotificationId]) REFERENCES [dbo].[Notifications] ([Id]) ON DELETE CASCADE,
                        CONSTRAINT [FK_NotificationReads_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [dbo].[Users] ([Id]) ON DELETE NO ACTION
                    );
                END
            ");

            migrationBuilder.Sql(@"
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_NotificationReads_NotificationId_UserId' AND object_id = OBJECT_ID(N'[dbo].[NotificationReads]'))
                    CREATE UNIQUE INDEX [IX_NotificationReads_NotificationId_UserId] ON [dbo].[NotificationReads] ([NotificationId], [UserId]);
            ");

            migrationBuilder.Sql(@"
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_NotificationReads_UserId' AND object_id = OBJECT_ID(N'[dbo].[NotificationReads]'))
                    CREATE INDEX [IX_NotificationReads_UserId] ON [dbo].[NotificationReads] ([UserId]);
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "NotificationReads");
        }
    }
}
