using System.Globalization;
using EstokDemo.Core;
using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Exceptions;
using EstokDemo.Tests.Unit.Common;
using Xunit;

namespace EstokDemo.Tests.Unit.Domain.Entities;

/// <summary>FON-18: ondalık miktar ve birim kuralları (metre 2 ondalık, adet tam sayı).</summary>
public sealed class DecimalQuantityTests
{
    private const int Warehouse = 1;

    private static Product NewProduct(UnitOfMeasure unit) => new()
    {
        Id = 7,
        Code = ProductCode.Create("SRT-1"),
        Name = "Şerit LED",
        CategoryId = 1,
        UnitPrice = Money.CreateTurkishLira(12.40m),
        UnitId = unit.Id,
        Unit = unit,
        IsActive = true
    };

    [Fact]
    public void Metre_AllowsTwoDecimals_ForReceiveIssueAndCount()
    {
        var product = NewProduct(TestUnits.Metre);

        product.ReceiveStock(Warehouse, 12.5m);
        product.IssueStock(Warehouse, 2.25m);
        Assert.Equal(10.25m, product.StockQuantity);

        product.RecordStockCount(Warehouse, 9.75m);
        Assert.Equal(9.75m, product.StockQuantity);

        var error = Assert.Throws<ValidationException>(() => product.IssueStock(Warehouse, 0.005m));
        Assert.Contains("2 ondalık", error.Message);
        Assert.Equal(9.75m, product.StockQuantity);
    }

    [Fact]
    public void Adet_RejectsFractionalQuantities()
    {
        var product = NewProduct(TestUnits.Adet);

        var error = Assert.Throws<ValidationException>(() => product.ReceiveStock(Warehouse, 2.5m));
        Assert.Contains("tam sayı", error.Message);
        Assert.Equal(0m, product.StockQuantity);

        product.ReceiveStock(Warehouse, 3m);
        Assert.Throws<ValidationException>(() => product.ReserveStock(Warehouse, 0.5m));
        Assert.Equal(3m, product.StockQuantity);
    }

    [Fact]
    public void Unit_CannotChange_WhileStockExists()
    {
        var product = NewProduct(TestUnits.Adet);
        product.ReceiveStock(Warehouse, 10m);

        Assert.Throws<InvalidOperationException>(() => product.Update(
            product.Code, product.Name, null, null, product.CategoryId, product.UnitPrice, 0m, unitId: TestUnits.Metre.Id));

        product.IssueStock(Warehouse, 10m);
        product.Update(product.Code, product.Name, null, null, product.CategoryId, product.UnitPrice, 0m, unitId: TestUnits.Metre.Id);
        Assert.Equal(TestUnits.Metre.Id, product.UnitId);
    }

    [Fact]
    public void InvoiceLine_FractionalQuantity_RoundsMoneyToKurus()
    {
        var item = new InvoiceItem { Quantity = 2.5m, UnitPrice = 12.40m, VatRate = 20 };
        item.Calculate();

        Assert.Equal(6.20m, item.VatAmount);   // 31,00 × %20
        Assert.Equal(37.20m, item.LineTotal);
        Assert.Equal(31.00m, (Money.CreateTurkishLira(12.40m) * 2.5m).Amount);
    }

    [Theory]
    [InlineData("5.000", null, "5")]
    [InlineData("2.500", "m", "2.5 m")]
    [InlineData("0.125", "kg", "0.125 kg")]
    public void Format_DropsTrailingZeros(string value, string? unit, string expected) =>
        Assert.Equal(expected, Quantities.Format(decimal.Parse(value, CultureInfo.InvariantCulture), unit, CultureInfo.InvariantCulture));

    [Fact]
    public void Format_UsesTurkishSeparator_ForPdf() =>
        Assert.Equal("1250,5 m", Quantities.Format(1250.500m, "m", new CultureInfo("tr-TR")));

    [Theory]
    [InlineData(0, "1")]
    [InlineData(2, "0.01")]
    [InlineData(3, "0.001")]
    public void Step_MatchesUnitDecimals(int decimals, string expected) => Assert.Equal(expected, Quantities.Step(decimals));
}
