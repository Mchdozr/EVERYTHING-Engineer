using System.Data;
using System.Data.Common;
using EstokDemo.Core;
using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace EstokDemo.Infrastructure.Repositories;

/// <summary>
/// EŞZ-01: belge numarası <c>MAX+1</c> + süreç içi kilit yerine DocumentCounters satırından alınır.
/// UPDATE satırı transaction sonuna kadar kilitler; aynı türdeki ikinci istek bekler, numara
/// çakışmaz ve birden fazla API kopyasında da çalışır. Belgeyi ekleyen transaction içinde
/// çağrılırsa rollback numarayı da geri alır (boşluksuz numara).
/// </summary>
internal static class DocumentNumberGenerator
{
    // Sayaç satırı yoksa (yeni yıl / eski kurulum) mevcut belgelerin en büyük numarasından başlanır.
    // Tablo ve kolon adı sabittir (kullanıcı girdisi değil).
    private const string NextNumberSql = """
        SET NOCOUNT ON;
        DECLARE @next int;
        UPDATE dbo.DocumentCounters
           SET @next = LastNumber = LastNumber + 1
         WHERE DocumentType = @type AND [Year] = @year;
        IF @@ROWCOUNT = 0
        BEGIN
            DECLARE @seed int = (
                SELECT ISNULL(MAX(TRY_CAST(SUBSTRING({1}, LEN(@prefix) + 1, 20) AS int)), 0)
                  FROM dbo.{0} WITH (UPDLOCK, HOLDLOCK)
                 WHERE {1} LIKE @prefix + '%');
            BEGIN TRY
                INSERT INTO dbo.DocumentCounters (DocumentType, [Year], LastNumber) VALUES (@type, @year, @seed + 1);
                SET @next = @seed + 1;
            END TRY
            BEGIN CATCH
                IF ERROR_NUMBER() NOT IN (2601, 2627) THROW;
                UPDATE dbo.DocumentCounters
                   SET @next = LastNumber = LastNumber + 1
                 WHERE DocumentType = @type AND [Year] = @year;
            END CATCH
        END
        SELECT @next;
        """;

    public static async Task<string> NextInvoiceNumberAsync(ApplicationDbContext context)
    {
        var settings = await LoadSettingsAsync(context);
        return await NextAsync(context, settings, settings.InvoicePrefix, "Invoices", "InvoiceNumber");
    }

    public static async Task<string> NextOrderNumberAsync(ApplicationDbContext context)
    {
        var settings = await LoadSettingsAsync(context);
        return await NextAsync(context, settings, settings.OrderPrefix, "SalesOrders", "OrderNumber");
    }

    // ÜRN-04: önek, yıl ve hane sayısı işletme ayarlarından (aynı transaction içinde okunur).
    private static async Task<BusinessSettings> LoadSettingsAsync(ApplicationDbContext context) =>
        await context.BusinessSettings.AsNoTracking()
            .FirstOrDefaultAsync(settings => settings.Id == BusinessSettings.SingletonId)
        ?? new BusinessSettings();

    private static async Task<string> NextAsync(
        ApplicationDbContext context, BusinessSettings settings, string type, string table, string column)
    {
        // Yıl işletme takviminden: UTC kullanılınca Türkiye'de yılbaşının ilk 3 saatinde eski yılın
        // numarası veriliyordu. Yılsız numarada tek sayaç (Year = 0).
        var year = TurkeyTime.TodayForReports.Year;
        var prefix = settings.NumberPrefix(type, year);
        var counterYear = settings.NumberIncludesYear ? year : 0;

        await context.Database.OpenConnectionAsync();
        try
        {
            await using var command = context.Database.GetDbConnection().CreateCommand();
            command.CommandText = string.Format(NextNumberSql, table, column);
            command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
            AddParameter(command, "@type", DbType.AnsiString, type);
            AddParameter(command, "@year", DbType.Int32, counterYear);
            AddParameter(command, "@prefix", DbType.String, prefix);

            var next = Convert.ToInt32(await command.ExecuteScalarAsync());
            return settings.FormatNumber(type, year, next);
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }

    private static void AddParameter(DbCommand command, string name, DbType type, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.DbType = type;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
