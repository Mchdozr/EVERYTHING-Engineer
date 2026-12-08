using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using EstokDemo.Core;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace EstokDemo.Infrastructure.Services;

public class InvoicePdfService : IInvoicePdfService
{
    private const int MaxInvoiceItemsForPdf = 2000;

    // ASYNC-FIX: License is a process-wide static. Setting it on every
    // GenerateInvoicePdf call is a benign race (writers all set the same value)
    // but it's a misuse of static state in a hot path. Hoisted to a static
    // constructor so the assignment runs exactly once per process load.
    static InvoicePdfService()
    {
        // Program.cs yapılandırmadan (QuestPdf:License) atadıysa onu koru (ÜRN-03).
        QuestPDF.Settings.License ??= LicenseType.Community;
    }

    public byte[] GenerateInvoicePdf(InvoiceDto invoice, InvoicePartyDto? seller, InvoicePartyDto? buyer)
    {
        if (invoice.Items.Count > MaxInvoiceItemsForPdf)
        {
            throw new InvalidOperationException(
                $"Invoice has too many items ({invoice.Items.Count}) for PDF generation; max allowed is {MaxInvoiceItemsForPdf}.");
        }

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(30);
                page.DefaultTextStyle(x => x.FontSize(9).FontFamily("Arial"));

                page.Header().Element(c => ComposeHeader(c, invoice, seller, buyer));
                page.Content().Element(c => ComposeContent(c, invoice));
                page.Footer().Element(ComposeFooter);
            });
        });

        return document.GeneratePdf();
    }

    private void ComposeHeader(IContainer container, InvoiceDto invoice, InvoicePartyDto? seller, InvoicePartyDto? buyer)
    {
        container.Column(column =>
        {
            column.Item().Row(row =>
            {
                // FON-13 / ÜRN-01: satıcı firma profilinden (önceden sabit "Demo Firma A.Ş., VKN 1234567890").
                row.RelativeItem().Column(col =>
                {
                    if (seller == null || string.IsNullOrWhiteSpace(seller.Title))
                    {
                        col.Item().Text("Firma bilgileri tanımlı değil").Bold().FontSize(14).FontColor(Colors.Red.Darken2);
                        col.Item().Text("Ayarlar > Firma bölümünden unvan, vergi no ve adres girin.").FontSize(8);
                    }
                    else
                    {
                        col.Item().Text(seller.Title).Bold().FontSize(14).FontColor(Colors.Blue.Darken3);
                        ComposePartyDetails(col, seller);
                    }
                });

                row.ConstantItem(200).AlignRight().Column(col =>
                {
                    col.Item().Background(Colors.Blue.Darken3).Padding(8).AlignCenter()
                        .Text("FATURA").Bold().FontSize(16).FontColor(Colors.White);

                    col.Item().PaddingTop(8).Row(r =>
                    {
                        r.RelativeItem().Text("Fatura No:").SemiBold().FontSize(9);
                        r.RelativeItem().AlignRight().Text(invoice.InvoiceNumber).FontSize(9);
                    });
                    col.Item().Row(r =>
                    {
                        r.RelativeItem().Text("Tarih:").SemiBold().FontSize(9);
                        // FON-10: tarih UTC tutuluyor; TR saatiyle 00:00–03:00 arası faturalar önceki günü gösteriyordu.
                        r.RelativeItem().AlignRight().Text(TurkeyTime.FormatTurkeyDate(invoice.IssueDate)).FontSize(9);
                    });
                    if (invoice.DueDate.HasValue)
                    {
                        col.Item().Row(r =>
                        {
                            r.RelativeItem().Text("Vade:").SemiBold().FontSize(9);
                            r.RelativeItem().AlignRight().Text(TurkeyTime.FormatTurkeyDate(invoice.DueDate.Value)).FontSize(9);
                        });
                    }
                    col.Item().Row(r =>
                    {
                        r.RelativeItem().Text("Durum:").SemiBold().FontSize(9);
                        r.RelativeItem().AlignRight().Text(invoice.StatusText).FontSize(9);
                    });
                });
            });

            column.Item().PaddingTop(15).LineHorizontal(1).LineColor(Colors.Grey.Lighten2);

            // Müşteri Bilgileri
            column.Item().PaddingTop(10).Row(row =>
            {
                row.RelativeItem().Border(1).BorderColor(Colors.Grey.Lighten2).Padding(10).Column(col =>
                {
                    col.Item().Text("MÜŞTERİ BİLGİLERİ").Bold().FontSize(10).FontColor(Colors.Blue.Darken3);
                    col.Item().PaddingTop(5);

                    // FON-13: InvoiceDto.Customer API yanıtında hep boş (PII); alıcı ayrı verilir.
                    col.Item().Text(buyer?.Title ?? invoice.CustomerName).SemiBold();
                    if (buyer != null)
                        ComposePartyDetails(col, buyer);
                });
            });

            column.Item().PaddingTop(10);
        });
    }

    private void ComposeContent(IContainer container, InvoiceDto invoice)
    {
        container.Column(column =>
        {
            // Ürün Tablosu
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.ConstantColumn(30);   // #
                    columns.ConstantColumn(70);   // Ürün Kodu
                    columns.RelativeColumn(3);    // Ürün Adı
                    columns.ConstantColumn(62);   // Miktar + birim (FON-18: "2,5 m")
                    columns.ConstantColumn(75);   // Birim Fiyat
                    columns.ConstantColumn(45);   // KDV %
                    columns.ConstantColumn(50);   // İskonto %
                    columns.ConstantColumn(75);   // KDV Tutarı
                    columns.ConstantColumn(85);   // Tutar
                });

                table.Header(header =>
                {
                    var headerStyle = TextStyle.Default.Bold().FontSize(8).FontColor(Colors.White);

                    header.Cell().Background(Colors.Blue.Darken3).Padding(5).Text("#").Style(headerStyle);
                    header.Cell().Background(Colors.Blue.Darken3).Padding(5).Text("Ürün Kodu").Style(headerStyle);
                    header.Cell().Background(Colors.Blue.Darken3).Padding(5).Text("Ürün Adı").Style(headerStyle);
                    header.Cell().Background(Colors.Blue.Darken3).Padding(5).AlignRight().Text("Miktar").Style(headerStyle);
                    header.Cell().Background(Colors.Blue.Darken3).Padding(5).AlignRight().Text($"B.Fiyat ({CurrencyDisplay.Symbol})").Style(headerStyle);
                    header.Cell().Background(Colors.Blue.Darken3).Padding(5).AlignRight().Text("KDV %").Style(headerStyle);
                    header.Cell().Background(Colors.Blue.Darken3).Padding(5).AlignRight().Text("İsk. %").Style(headerStyle);
                    header.Cell().Background(Colors.Blue.Darken3).Padding(5).AlignRight().Text($"KDV ({CurrencyDisplay.Symbol})").Style(headerStyle);
                    header.Cell().Background(Colors.Blue.Darken3).Padding(5).AlignRight().Text($"Tutar ({CurrencyDisplay.Symbol})").Style(headerStyle);
                });

                for (int i = 0; i < invoice.Items.Count; i++)
                {
                    var item = invoice.Items[i];
                    var bgColor = i % 2 == 0 ? Colors.White : Colors.Grey.Lighten4;
                    var cellStyle = TextStyle.Default.FontSize(8);

                    table.Cell().Background(bgColor).Padding(4).Text($"{i + 1}").Style(cellStyle);
                    table.Cell().Background(bgColor).Padding(4).Text(item.ProductCode).Style(cellStyle);
                    table.Cell().Background(bgColor).Padding(4).Text(item.ProductName).Style(cellStyle);
                    table.Cell().Background(bgColor).Padding(4).AlignRight().Text(FormatQuantity(item.Quantity, item.UnitSymbol)).Style(cellStyle);
                    table.Cell().Background(bgColor).Padding(4).AlignRight().Text(FormatMoney(item.UnitPrice)).Style(cellStyle);
                    table.Cell().Background(bgColor).Padding(4).AlignRight().Text($"%{item.VatRate:0}").Style(cellStyle);
                    table.Cell().Background(bgColor).Padding(4).AlignRight().Text(item.DiscountRate > 0 ? $"%{item.DiscountRate:0}" : "-").Style(cellStyle);
                    table.Cell().Background(bgColor).Padding(4).AlignRight().Text(FormatMoney(item.VatAmount)).Style(cellStyle);
                    table.Cell().Background(bgColor).Padding(4).AlignRight().Text(FormatMoney(item.LineTotal)).Style(cellStyle);
                }
            });

            column.Item().PaddingTop(10);

            // Toplamlar
            column.Item().Row(row =>
            {
                row.RelativeItem().Column(col =>
                {
                    // KDV Dökümü
                    var vatGroups = invoice.Items
                        .GroupBy(i => i.VatRate)
                        .OrderBy(g => g.Key)
                        .ToList();

                    if (vatGroups.Count > 0)
                    {
                        col.Item().Text("KDV DÖKÜMÜ").Bold().FontSize(9).FontColor(Colors.Blue.Darken3);
                        col.Item().PaddingTop(3);

                        col.Item().Table(t =>
                        {
                            t.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn();
                                c.ConstantColumn(80);
                                c.ConstantColumn(80);
                            });

                            var hStyle = TextStyle.Default.Bold().FontSize(8);
                            t.Cell().Padding(2).Text("KDV Oranı").Style(hStyle);
                            t.Cell().Padding(2).AlignRight().Text($"Matrah ({CurrencyDisplay.Symbol})").Style(hStyle);
                            t.Cell().Padding(2).AlignRight().Text($"KDV ({CurrencyDisplay.Symbol})").Style(hStyle);

                            foreach (var g in vatGroups)
                            {
                                // Matrah ve KDV satir bazinda yuvarlanmis halleriyle
                                // toplanmali; aksi halde Matrah * Oran != KDV cikar ve
                                // muhasebeci "yanlis hesaplanmis fatura" der.
                                // Matrah = LineTotal - VatAmount (sum of rounded base
                                // after discount per line), VAT = sum of rounded VatAmount.
                                var baseAmount = g.Sum(i => i.LineTotal - i.VatAmount);
                                var vatAmount = g.Sum(i => i.VatAmount);
                                var rStyle = TextStyle.Default.FontSize(8);

                                t.Cell().Padding(2).Text($"%{g.Key:0}").Style(rStyle);
                                t.Cell().Padding(2).AlignRight().Text(FormatMoney(baseAmount)).Style(rStyle);
                                t.Cell().Padding(2).AlignRight().Text(FormatMoney(vatAmount)).Style(rStyle);
                            }
                        });
                    }

                    if (!string.IsNullOrEmpty(invoice.Notes))
                    {
                        col.Item().PaddingTop(10).Text("NOT:").Bold().FontSize(8);
                        col.Item().Text(invoice.Notes).FontSize(8).FontColor(Colors.Grey.Darken2);
                    }
                });

                row.ConstantItem(220).Column(col =>
                {
                    col.Item().Border(1).BorderColor(Colors.Grey.Lighten2).Padding(10).Column(summary =>
                    {
                        summary.Item().Row(r =>
                        {
                            r.RelativeItem().Text("Ara Toplam:").FontSize(9);
                            r.ConstantItem(90).AlignRight().Text(FormatMoney(invoice.SubTotal)).FontSize(9);
                        });

                        if (invoice.DiscountTotal > 0)
                        {
                            summary.Item().PaddingTop(3).Row(r =>
                            {
                                r.RelativeItem().Text("İskonto:").FontSize(9).FontColor(Colors.Red.Darken1);
                                r.ConstantItem(90).AlignRight().Text($"-{FormatMoney(invoice.DiscountTotal)}").FontSize(9).FontColor(Colors.Red.Darken1);
                            });
                        }

                        summary.Item().PaddingTop(3).Row(r =>
                        {
                            r.RelativeItem().Text("KDV Toplam:").FontSize(9);
                            r.ConstantItem(90).AlignRight().Text(FormatMoney(invoice.VatTotal)).FontSize(9);
                        });

                        summary.Item().PaddingTop(5).LineHorizontal(1).LineColor(Colors.Blue.Darken3);

                        summary.Item().PaddingTop(5).Row(r =>
                        {
                            r.RelativeItem().Text("GENEL TOPLAM:").Bold().FontSize(12).FontColor(Colors.Blue.Darken3);
                            r.ConstantItem(90).AlignRight().Text($"{FormatMoney(invoice.GrandTotal)} {CurrencyDisplay.Symbol}")
                                .Bold().FontSize(12).FontColor(Colors.Blue.Darken3);
                        });
                    });
                });
            });
        });
    }

    private static void ComposePartyDetails(ColumnDescriptor col, InvoicePartyDto party)
    {
        var tax = string.Join("  ", new[]
        {
            string.IsNullOrWhiteSpace(party.TaxOffice) ? null : $"Vergi Dairesi: {party.TaxOffice}",
            string.IsNullOrWhiteSpace(party.TaxNumber) ? null : $"VKN/TCKN: {party.TaxNumber}"
        }.Where(part => part != null));
        if (tax.Length > 0)
            col.Item().PaddingTop(3).Text(tax).FontSize(8);
        foreach (var line in party.AddressLines)
            col.Item().Text(line).FontSize(8);
        if (!string.IsNullOrWhiteSpace(party.Phone))
            col.Item().Text($"Tel: {party.Phone}").FontSize(8);
    }

    private void ComposeFooter(IContainer container)
    {
        container.Column(col =>
        {
            col.Item().LineHorizontal(1).LineColor(Colors.Grey.Lighten2);
            col.Item().PaddingTop(5).Row(row =>
            {
                row.RelativeItem().Text(text =>
                {
                    // FON-13: "elektronik ortamda oluşturulmuştur" ifadesi belgeyi e-Fatura/e-Arşiv gibi gösteriyordu.
                    text.Span("Bu belge bilgilendirme amaçlıdır; e-Fatura / e-Arşiv fatura yerine geçmez.")
                        .FontSize(7).FontColor(Colors.Grey.Medium);
                });
                row.RelativeItem().AlignRight().Text(text =>
                {
                    text.Span("Sayfa ").FontSize(7);
                    text.CurrentPageNumber().FontSize(7);
                    text.Span(" / ").FontSize(7);
                    text.TotalPages().FontSize(7);
                });
            });
        });
    }

    // FON-18: "2,5 m", "12 adet" (sondaki sıfırlar yok, Türkçe ondalık ayırıcı).
    private static string FormatQuantity(decimal quantity, string? unitSymbol) =>
        Quantities.Format(quantity, unitSymbol, new System.Globalization.CultureInfo("tr-TR"));

    private static string FormatMoney(decimal amount)
    {
        return amount.ToString("N2", new System.Globalization.CultureInfo("tr-TR"));
    }
}
