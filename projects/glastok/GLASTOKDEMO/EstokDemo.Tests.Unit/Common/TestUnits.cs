using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;

namespace EstokDemo.Tests.Unit.Common;

/// <summary>
/// FON-18: bellek içi test veritabanlarına varsayılan birimler (migration'daki tohumla aynı Id'ler).
/// SQL Server testleri birimleri migration'dan alır.
/// </summary>
internal static class TestUnits
{
    public static UnitOfMeasure Adet => new() { Id = UnitOfMeasure.DefaultId, Code = "ADET", Name = "Adet", Symbol = "adet", DecimalPlaces = 0 };
    public static UnitOfMeasure Metre => new() { Id = 2, Code = "M", Name = "Metre", Symbol = "m", DecimalPlaces = 2 };

    public static void AddDefaults(ApplicationDbContext context)
    {
        context.Units.AddRange(Adet, Metre);
        context.SaveChanges();
    }
}
