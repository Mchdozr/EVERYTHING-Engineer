using System.Text;
using ClosedXML.Excel;
using EstokDemo.Application.Imports;
using EstokDemo.Core.Exceptions;
using FluentAssertions;
using Xunit;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace EstokDemo.Tests.Unit.Application.Imports;

public class ProductFileParserTests
{
    [Fact]
    public void Excel_header_row_reads_code_name_and_turkish_price()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Urunler");
        sheet.Cell(1, 1).Value = "Ürün Kodu";
        sheet.Cell(1, 2).Value = "Ürün Adı";
        sheet.Cell(1, 3).Value = "Birim Fiyat";
        sheet.Cell(1, 4).Value = "Barkod";
        sheet.Cell(2, 1).Value = "SKU-1";
        sheet.Cell(2, 2).Value = "Civata";
        sheet.Cell(2, 3).Value = "1.250,50 TL";
        sheet.Cell(2, 4).Value = "8690000000001";
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;

        var rows = ProductFileParser.Parse(stream, "liste.xlsx");

        rows.Should().ContainSingle();
        rows[0].Code.Should().Be("SKU-1");
        rows[0].Name.Should().Be("Civata");
        rows[0].UnitPrice.Should().Be(1250.50m);
        rows[0].Barcode.Should().Be("8690000000001");
    }

    [Fact]
    public void Pdf_line_reads_code_name_and_price()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var pdf = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(20);
                page.Content().Column(column =>
                {
                    column.Item().Text("Kod Ad Fiyat");
                    column.Item().Text("A100 Civata 12,50");
                });
            });
        }).GeneratePdf();

        var rows = ProductFileParser.Parse(new MemoryStream(pdf), "liste.pdf");

        rows.Should().Contain(row => row.Code == "A100" && row.Name == "Civata" && row.UnitPrice == 12.50m);
    }

    [Fact]
    public void Template_contains_one_sample_product()
    {
        var rows = ProductFileParser.Parse(new MemoryStream(ProductFileParser.CreateTemplate()), "sablon.xlsx");
        rows.Should().ContainSingle();
        rows[0].Code.Should().Be("ORN-001");
        rows[0].Name.Should().Be("Ornek urun");
    }

    [Theory]
    [InlineData("12,5", 12.5)]
    [InlineData("1.234,50", 1234.50)]
    [InlineData("1,234.50", 1234.50)]
    [InlineData("1.250", 1250)]
    [InlineData("0,125", 0.125)]
    [InlineData("0.125", 0.125)]
    public void ParsePrice_accepts_tr_and_en(string raw, decimal expected)
    {
        ProductFileParser.ParsePrice(raw).Should().Be(expected);
    }

    [Fact]
    public void Excel_numeric_price_with_three_decimals_is_not_multiplied()
    {
        // İÇE-01: sayı hücresi "0.125" metnine çevrilip binlik ayırıcı sanılıyordu → 125 TL.
        var rows = ProductFileParser.Parse(Excel(
            new object?[] { "Kod", "Ad", "Fiyat", "MinStok" },
            new object?[] { "A-1", "Serit Led metre", 0.125, 5.5 },
            new object?[] { "A-2", "Kablo", 2.375, 3 }), "fiyat.xlsx");

        rows.Should().HaveCount(2);
        rows[0].UnitPrice.Should().Be(0.125m);
        rows[0].MinStockLevel.Should().Be(5.5m); // FON-18: minimum stok ondalıklı olabilir (metre)
        rows[1].UnitPrice.Should().Be(2.375m);
        rows.Should().OnlyContain(row => row.ParseError == null);
    }

    [Fact]
    public void Unreadable_or_empty_price_is_reported_as_row_error()
    {
        // İÇE-05: okunamayan fiyat sessizce 0 TL olmamalı.
        var rows = ProductFileParser.Parse(Excel(
            new object?[] { "Kod", "Ad", "Fiyat" },
            new object?[] { "B-1", "Fiyatsiz", "abc" },
            new object?[] { "B-2", "Bos fiyat", null },
            new object?[] { "B-3", "Negatif", -5 },
            new object?[] { "B-4", "Gecerli", "12,50" }), "fiyat.xlsx");

        rows.Should().HaveCount(4);
        rows[0].ParseError.Should().Contain("okunamadı");
        rows[1].ParseError.Should().Be("Fiyat boş.");
        rows[2].ParseError.Should().Contain("negatif");
        rows[3].ParseError.Should().BeNull();
        rows[3].UnitPrice.Should().Be(12.50m);
    }

    [Fact]
    public void Missing_price_column_keeps_zero_price_without_error()
    {
        var rows = ProductFileParser.Parse(Excel(
            new object?[] { "Kod", "Ad" },
            new object?[] { "C-1", "Fiyat sutunu yok" }), "liste.xlsx");

        rows.Should().ContainSingle();
        rows[0].UnitPrice.Should().Be(0);
        rows[0].ParseError.Should().BeNull();
    }

    [Theory]
    [InlineData("bozuk.xlsx", "bu bir excel değil")]
    [InlineData("bozuk.pdf", "%PDF-1.4 bozuk")]
    public void Corrupt_file_throws_validation_exception(string fileName, string content)
    {
        // İÇE-07: kütüphane istisnası 500 (önceden HTTP 200 + statusCode:500) yerine 400'e eşlenen doğrulama hatası olmalı.
        var act = () => ProductFileParser.Parse(new MemoryStream(Encoding.UTF8.GetBytes(content)), fileName);

        act.Should().Throw<ValidationException>().WithMessage("Dosya okunamadı*");
    }

    internal static MemoryStream Excel(params object?[][] rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Urunler");
        for (var r = 0; r < rows.Length; r++)
        {
            for (var c = 0; c < rows[r].Length; c++)
            {
                var cell = sheet.Cell(r + 1, c + 1);
                switch (rows[r][c])
                {
                    case null: break;
                    case string text: cell.Value = text; break;
                    case int number: cell.Value = number; break;
                    case double number: cell.Value = number; break;
                }
            }
        }
        var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }
}
