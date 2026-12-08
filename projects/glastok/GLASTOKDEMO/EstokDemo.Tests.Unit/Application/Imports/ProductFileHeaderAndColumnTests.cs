using EstokDemo.Application.Imports;
using FluentAssertions;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Xunit;

namespace EstokDemo.Tests.Unit.Application.Imports;

/// <summary>
/// İÇE-03: başlık satırı yalnızca ilk satırda aranmaz; üstteki liste/firma başlığı ne sütun başlığı
/// sayılır ne de ürün olur. İÇE-04: boşlukla hizalı PDF tablolarında sütunlar X konumundan ayrılır.
/// </summary>
public class ProductFileHeaderAndColumnTests
{
    [Fact]
    public void Title_sentence_above_header_is_not_used_as_header()
    {
        var result = ProductFileParser.ParseDetailed(ProductFileParserTests.Excel(
            new object?[] { "URUN FIYAT LISTESI 2026" },
            new object?[] { "Kod", "Ad", "Fiyat" },
            new object?[] { "A-1", "Civata M8", "12,50" },
            new object?[] { "A-2", "Somun M8", "3,75" }), "liste.xlsx");

        result.HeaderRow.Should().Be(2);
        result.Rows.Select(r => (r.Code, r.Name, r.UnitPrice)).Should().Equal(
            ("A-1", "Civata M8", 12.50m),
            ("A-2", "Somun M8", 3.75m));
    }

    [Fact]
    public void Neutral_title_and_header_row_are_not_imported_as_products()
    {
        var rows = ProductFileParser.Parse(ProductFileParserTests.Excel(
            new object?[] { "LEDAJANS FIYAT LISTESI" },
            new object?[] { "Ürün Adı", "Birim Fiyat (TL)" },
            new object?[] { "Led Panel 60x60", "1.250,00" }), "liste.xlsx");

        rows.Should().ContainSingle();
        rows[0].Name.Should().Be("Led Panel 60x60");
        rows[0].UnitPrice.Should().Be(1250m);
    }

    [Fact]
    public void Summary_rows_below_the_table_are_neither_products_nor_errors()
    {
        var rows = ProductFileParser.Parse(ProductFileParserTests.Excel(
            new object?[] { "Kod", "Ad", "Fiyat" },
            new object?[] { "A-1", "Civata", "1.250,00" },
            new object?[] { "A-2", "Toplam Kontrol Paneli", "450,90" },
            new object?[] { "Ara Toplam", "", "1.700,90" },
            new object?[] { "", "GENEL TOPLAM:", "2.041,08" }), "liste.xlsx");

        rows.Select(r => (r.Code, r.Name, r.ParseError)).Should().Equal(
            ("A-1", "Civata", (string?)null),
            ("A-2", "Toplam Kontrol Paneli", (string?)null));
    }

    [Fact]
    public void Repeated_header_rows_are_skipped()
    {
        var rows = ProductFileParser.Parse(ProductFileParserTests.Excel(
            new object?[] { "Kod", "Ad", "Fiyat" },
            new object?[] { "A-1", "Civata", "1" },
            new object?[] { "Kod", "Ad", "Fiyat" },
            new object?[] { "A-2", "Somun", "2" }), "liste.xlsx");

        rows.Select(r => r.Code).Should().Equal("A-1", "A-2");
    }

    [Fact]
    public void Space_aligned_pdf_table_keeps_multi_word_names_and_prices()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var pdf = Document.Create(container => container.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(20);
            page.Content().Column(column =>
            {
                column.Item().Text("LEDAJANS FIYAT LISTESI 2026");
                column.Item().Table(table =>
                {
                    table.ColumnsDefinition(columns =>
                    {
                        columns.ConstantColumn(90);
                        columns.ConstantColumn(220);
                        columns.ConstantColumn(90);
                    });
                    foreach (var (code, name, price) in new[]
                             {
                                 ("Kod", "Ad", "Fiyat"),
                                 ("LED-001", "Led Panel 60x60 Beyaz", "1.250,00"),
                                 ("LED-002", "Serit Led 5 metre", "349,90")
                             })
                    {
                        table.Cell().Text(code);
                        table.Cell().Text(name);
                        table.Cell().Text(price);
                    }
                });
            });
        })).GeneratePdf();

        var rows = ProductFileParser.Parse(new MemoryStream(pdf), "liste.pdf");

        rows.Select(r => (r.Code, r.Name, r.UnitPrice, r.ParseError)).Should().Equal(
            ("LED-001", "Led Panel 60x60 Beyaz", 1250.00m, (string?)null),
            ("LED-002", "Serit Led 5 metre", 349.90m, (string?)null));
    }

    [Fact]
    public void Unrecognized_headers_can_be_mapped_manually()
    {
        static MemoryStream File() => ProductFileParserTests.Excel(
            new object?[] { "Referans", "Cinsi", "Tutar" },
            new object?[] { "X-1", "Kablo", "7,25" });

        ProductFileParser.ParseDetailed(File(), "liste.xlsx").HeaderRow.Should().BeNull();

        var mapped = ProductFileParser.ParseDetailed(File(), "liste.xlsx", new ProductFileParseOptions(
            HeaderRow: 1,
            Columns: new Dictionary<string, int> { ["code"] = 0, ["name"] = 1, ["price"] = 2 }));

        mapped.HeaderRow.Should().Be(1);
        mapped.HeaderCells.Should().Equal("Referans", "Cinsi", "Tutar");
        mapped.Rows.Should().ContainSingle();
        mapped.Rows[0].Should().Match<EstokDemo.Application.DTOs.ProductFileRow>(
            r => r.Code == "X-1" && r.Name == "Kablo" && r.UnitPrice == 7.25m && r.ParseError == null);
    }

    [Fact]
    public void Manual_header_keeps_recognized_columns_and_adds_chosen_ones()
    {
        // Elle seçilen başlıkta tanınan fiyat/barkod sütunları korunur; kod/ad kullanıcı seçer.
        var result = ProductFileParser.ParseDetailed(ProductFileParserTests.Excel(
                new object?[] { "TEDARIKCI A.S. FIYAT LISTESI" },
                new object?[] { "Referans", "Cinsi", "Satış Fiyatı", "Barkod" },
                new object?[] { "TDR-901", "Led Panel 60x60", "1.250,00", "8690000099901" }),
            "liste.xlsx",
            new ProductFileParseOptions(
                HeaderRow: 2,
                Columns: new Dictionary<string, int> { ["code"] = 0, ["name"] = 1 }));

        result.Columns.Should().BeEquivalentTo(new Dictionary<string, int>
        {
            ["code"] = 0, ["name"] = 1, ["price"] = 2, ["barcode"] = 3
        });
        result.Rows.Should().ContainSingle();
        result.Rows[0].Should().Match<EstokDemo.Application.DTOs.ProductFileRow>(r =>
            r.Code == "TDR-901" && r.Name == "Led Panel 60x60" && r.UnitPrice == 1250m
            && r.Barcode == "8690000099901" && r.ParseError == null);
    }

    [Fact]
    public void Common_supplier_headers_are_recognized_below_a_title()
    {
        var result = ProductFileParser.ParseDetailed(ProductFileParserTests.Excel(
            new object?[] { "TEDARIKCI A.S. FIYAT LISTESI" },
            new object?[] { "Stok No", "Tanım", "Satış Fiyatı", "Barkod" },
            new object?[] { "TDR-951", "Led Panel 60x60", "1.250,00", "8690000099501" }), "liste.xlsx");

        result.HeaderRow.Should().Be(2);
        result.Columns.Should().BeEquivalentTo(new Dictionary<string, int>
        {
            ["code"] = 0, ["name"] = 1, ["price"] = 2, ["barcode"] = 3
        });
        result.Rows.Select(r => (r.Code, r.Name, r.UnitPrice, r.Barcode)).Should().Equal(
            ("TDR-951", "Led Panel 60x60", 1250m, "8690000099501"));
    }

    [Fact]
    public void Headerless_rows_take_long_digit_value_as_barcode_not_name()
    {
        // Barkod metin veya Excel sayı hücresi olabilir; kısa sayılar (60x60, 5) adda kalır.
        var rows = ProductFileParser.Parse(ProductFileParserTests.Excel(
            new object?[] { "TDR-951", "Led Panel 60x60 Beyaz", "1.250,00", "8690000099501" },
            new object?[] { "TDR-952", "Serit Led 5 metre", "349,90", 8690000099502d }), "liste.xlsx");

        rows.Select(r => (r.Code, r.Name, r.UnitPrice, r.Barcode, r.ParseError)).Should().Equal(
            ("TDR-951", "Led Panel 60x60 Beyaz", 1250m, "8690000099501", (string?)null),
            ("TDR-952", "Serit Led 5 metre", 349.90m, "8690000099502", (string?)null));
    }
}
