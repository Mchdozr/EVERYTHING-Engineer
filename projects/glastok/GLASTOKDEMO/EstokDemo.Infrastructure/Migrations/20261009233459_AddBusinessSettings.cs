using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EstokDemo.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBusinessSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BusinessSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false),
                    InvoicePrefix = table.Column<string>(type: "varchar(8)", unicode: false, maxLength: 8, nullable: false),
                    OrderPrefix = table.Column<string>(type: "varchar(8)", unicode: false, maxLength: 8, nullable: false),
                    NumberIncludesYear = table.Column<bool>(type: "bit", nullable: false),
                    NumberDigits = table.Column<int>(type: "int", nullable: false),
                    VatRates = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    DefaultVatRate = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    CurrencyCode = table.Column<string>(type: "varchar(3)", unicode: false, maxLength: 3, nullable: false),
                    CurrencySymbol = table.Column<string>(type: "nvarchar(5)", maxLength: 5, nullable: false),
                    UtcOffsetMinutes = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BusinessSettings", x => x.Id);
                    table.CheckConstraint("CK_BusinessSettings_NumberDigits", "[NumberDigits] BETWEEN 3 AND 9");
                    table.CheckConstraint("CK_BusinessSettings_Singleton", "[Id] = 1");
                    table.CheckConstraint("CK_BusinessSettings_UtcOffset", "[UtcOffsetMinutes] BETWEEN -720 AND 840");
                });

            migrationBuilder.InsertData(
                table: "BusinessSettings",
                columns: new[] { "Id", "CurrencyCode", "CurrencySymbol", "DefaultVatRate", "InvoicePrefix", "NumberDigits", "NumberIncludesYear", "OrderPrefix", "UpdatedAt", "UtcOffsetMinutes", "VatRates" },
                values: new object[] { 1, "TRY", "₺", 20m, "FTR", 5, true, "SIP", null, 180, "0;1;10;20" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BusinessSettings");
        }
    }
}
