using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstokDemo.Infrastructure.Migrations
{
    /// <summary>
    /// ÜRN-01: InitialCreate'in her kuruluma eklediği "Elektronik / Gıda / Giyim" tohum kategorileri
    /// kaldırılır. Yalnızca adı değiştirilmemiş ve hiçbir ürünün (pasif dahil) kullanmadığı kayıtlar
    /// silinir; kullanılan veya yeniden adlandırılan kategorilere dokunulmaz.
    /// </summary>
    public partial class RemoveUnusedSeedCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE c
                FROM [Categories] AS c
                WHERE c.[Id] IN (1, 2, 3)
                  AND c.[Name] IN (N'Elektronik', N'Gıda', N'Giyim')
                  AND NOT EXISTS (SELECT 1 FROM [Products] AS p WHERE p.[CategoryId] = c.[Id]);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                SET IDENTITY_INSERT [Categories] ON;
                INSERT INTO [Categories] ([Id], [Name], [Description], [IsActive], [CreatedAt])
                SELECT v.[Id], v.[Name], v.[Description], CAST(1 AS bit), '2026-09-01T12:35:31.829'
                FROM (VALUES (1, N'Elektronik', N'Elektronik ürünler'),
                             (2, N'Gıda', N'Gıda ürünleri'),
                             (3, N'Giyim', N'Giyim ürünleri')) AS v([Id], [Name], [Description])
                WHERE NOT EXISTS (SELECT 1 FROM [Categories] AS c WHERE c.[Id] = v.[Id] OR c.[Name] = v.[Name]);
                SET IDENTITY_INSERT [Categories] OFF;
                """);
        }
    }
}
