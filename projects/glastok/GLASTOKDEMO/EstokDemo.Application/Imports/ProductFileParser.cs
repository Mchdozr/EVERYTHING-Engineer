using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using EstokDemo.Application.DTOs;
using EstokDemo.Core;
using EstokDemo.Core.Exceptions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace EstokDemo.Application.Imports;

/// <summary>
/// İÇE-03: başlık satırı (1'den başlayan, boş satırlar sayılmaz; 0 = başlık yok) ve sütun eşlemesi
/// (alan → 0'dan başlayan sütun; -1 = kullanma) elle verilebilir. Verilmezse otomatik algılanır.
/// Alanlar: code, name, price, barcode, description, min, category.
/// </summary>
public sealed record ProductFileParseOptions(int? HeaderRow = null, IReadOnlyDictionary<string, int>? Columns = null);

/// <summary>Ayrıştırma sonucu ve ön izleme için algılanan başlık/sütun bilgisi.</summary>
public sealed class ProductFileParseResult
{
    public required IReadOnlyList<ProductFileRow> Rows { get; init; }
    /// <summary>Başlık satırı (1'den başlar); null = başlık bulunamadı/yok.</summary>
    public int? HeaderRow { get; init; }
    /// <summary>Başlık satırındaki sütun metinleri (sütun seçimi için).</summary>
    public IReadOnlyList<string> HeaderCells { get; init; } = Array.Empty<string>();
    /// <summary>Alan → sütun (0'dan başlar).</summary>
    public IReadOnlyDictionary<string, int> Columns { get; init; } = new Dictionary<string, int>();
}

public static class ProductFileParser
{
    public const int MaxRows = 1000;
    public const decimal MaxUnitPrice = 999_999_999.99m;
    /// <summary>Başlık satırı ilk bu kadar satırda aranır (üstte firma/liste başlığı olabilir).</summary>
    public const int HeaderSearchRows = 15;

    public static readonly string[] Fields = ["code", "name", "price", "barcode", "description", "min", "category", "unit"];

    private static readonly string[] CodeHeaders = ["kod", "kodu", "urun kodu", "stok kodu", "malzeme kodu", "parca kodu", "stok no", "urun no", "malzeme no", "parca no", "code", "sku"];
    private static readonly string[] NameHeaders = ["ad", "adi", "urun adi", "urun", "urun ismi", "stok adi", "malzeme adi", "malzeme", "tanim", "tanimi", "urun tanimi", "stok tanimi", "malzeme tanimi", "name", "product"];
    private static readonly string[] PriceHeaders = ["fiyat", "fiyati", "birim fiyat", "birim fiyati", "satis fiyati", "liste fiyati", "price", "unitprice", "unit price"];
    private static readonly string[] BarcodeHeaders = ["barkod", "barkod no", "barcode", "ean"];
    private static readonly string[] DescriptionHeaders = ["aciklama", "description"];
    private static readonly string[] MinStockHeaders = ["min stok", "minimum stok", "minstok", "minstock"];
    private static readonly string[] CategoryHeaders = ["kategori", "category"];
    // FON-18: ölçü birimi sütunu.
    private static readonly string[] UnitHeaders = ["birim", "birimi", "olcu birimi", "unit", "uom"];
    // Tablonun altındaki özet satırları ("Toplam: 1.700,90") ürün değildir, hata satırı da sayılmaz.
    private static readonly string[] SummaryLabels =
        ["toplam", "genel toplam", "ara toplam", "toplam tutar", "net toplam", "kdv toplam", "kdv dahil toplam",
         "yekun", "total", "subtotal", "sub total", "grand total"];

    public static byte[] CreateTemplate()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Urunler");
        var headers = new[] { "Kod", "Ad", "Fiyat", "Barkod", "Aciklama", "MinStok", "Kategori", "Birim" };
        for (var i = 0; i < headers.Length; i++)
            sheet.Cell(1, i + 1).Value = headers[i];
        sheet.Cell(2, 1).Value = "ORN-001";
        sheet.Cell(2, 2).Value = "Ornek urun";
        sheet.Cell(2, 3).Value = 12.50m;
        sheet.Cell(2, 4).Value = "8690000000001";
        sheet.Cell(2, 5).Value = "Istege bagli aciklama";
        sheet.Cell(2, 6).Value = 0;
        sheet.Cell(2, 7).Value = "";
        sheet.Cell(2, 8).Value = "adet"; // FON-18: adet, m, m², kg, lt... (boşsa adet)
        sheet.Row(1).Style.Font.Bold = true;
        sheet.Columns().AdjustToContents();
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public static IReadOnlyList<ProductFileRow> Parse(Stream stream, string fileName)
        => ParseDetailed(stream, fileName).Rows;

    public static ProductFileParseResult ParseDetailed(Stream stream, string fileName, ProductFileParseOptions? options = null)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (extension is not ".xlsx" and not ".pdf")
            throw new InvalidOperationException("Yalnızca .xlsx veya .pdf yüklenebilir.");

        try
        {
            var matrix = extension == ".xlsx" ? ReadExcel(stream) : ReadPdf(stream);
            return ParseMatrix(matrix, options ?? new ProductFileParseOptions());
        }
        catch (Exception ex) when (ex is not (ValidationException or OperationCanceledException or OutOfMemoryException))
        {
            // İÇE-07: bozuk/yanlış biçimli dosyada kütüphane istisnası (zip, OpenXML, PDF) 500 yerine 400 dönsün.
            throw new ValidationException("Dosya okunamadı. Geçerli bir Excel (.xlsx) veya PDF dosyası yükleyin.", ex);
        }
    }

    // Hücre metni + Excel sayı hücresiyse sayısal değeri. Sayı hücresi metne çevrilip yeniden
    // ayrıştırılınca "0.125" binlik ayırıcı sanılıp 125 oluyordu (İÇE-01); sayı doğrudan kullanılır.
    private readonly record struct Cell(string Text, decimal? Number = null);

    // LooseSplit: sütun bilgisi yok (PDF satırı yalnızca tek boşluklarla bölündü); sütun eşlemesi
    // yerine sezgisel okuma (kod başta, fiyat sonda, 12-14 haneli rakam barkod) kullanılır.
    private sealed record MatrixRow(Cell[] Cells, bool LooseSplit = false);

    private static List<MatrixRow> ReadExcel(Stream stream)
    {
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheets.FirstOrDefault()
            ?? throw new ValidationException("Excel dosyasında sayfa yok.");
        var range = sheet.RangeUsed();
        if (range == null)
            return new List<MatrixRow>();

        var matrix = new List<MatrixRow>();
        foreach (var row in range.RowsUsed().Take(MaxRows + 1))
        {
            var last = row.LastCellUsed()?.Address.ColumnNumber ?? 0;
            if (last == 0)
                continue;
            var cells = new Cell[last];
            for (var col = 1; col <= last; col++)
                cells[col - 1] = ReadExcelCell(row.Cell(col));
            if (cells.Any(c => !string.IsNullOrWhiteSpace(c.Text)))
                matrix.Add(new MatrixRow(cells));
        }

        return matrix;
    }

    private static Cell ReadExcelCell(IXLCell cell)
    {
        if (cell.IsEmpty())
            return new Cell(string.Empty);
        if (cell.DataType == XLDataType.Number)
        {
            var value = cell.GetDouble();
            return new Cell(value.ToString(CultureInfo.InvariantCulture), ToDecimal(value));
        }
        return new Cell(cell.GetString().Trim());
    }

    private static decimal? ToDecimal(double value)
        => double.IsFinite(value) && Math.Abs(value) < 1e28 ? (decimal)value : null;

    private static List<MatrixRow> ReadPdf(Stream stream)
    {
        using var document = PdfDocument.Open(stream);
        var matrix = new List<MatrixRow>();
        foreach (var page in document.GetPages())
        {
            var grouped = page.GetWords()
                .GroupBy(word => Math.Round(word.BoundingBox.Bottom / 2d) * 2d)
                .OrderByDescending(group => group.Key);
            foreach (var group in grouped)
            {
                var row = ToRow(group.OrderBy(word => word.BoundingBox.Left).ToList());
                if (row.Cells.Any(c => !string.IsNullOrWhiteSpace(c.Text)))
                    matrix.Add(row);
                if (matrix.Count > MaxRows + HeaderSearchRows)
                    return matrix;
            }
        }

        return matrix;
    }

    // İÇE-04: boşlukla hizalı tablolarda sütunları kelimelerin X konumundan ayır. Kelimeler arası boşluk
    // yazı boyutunun ~0,8 katını aşarsa yeni sütun; tek boşluklu kelimeler aynı hücrede kalır.
    // Açık ayırıcı (| ; sekme) varsa onunla bölünür; sütun bulunamazsa satır tek boşluklarla bölünür.
    private static MatrixRow ToRow(IReadOnlyList<Word> words)
    {
        var line = string.Join(' ', words.Select(word => word.Text)).Trim();
        if (line.Contains('|'))
            return new MatrixRow(Cells(line.Split('|', StringSplitOptions.TrimEntries)));
        if (line.Contains(';'))
            return new MatrixRow(Cells(line.Split(';', StringSplitOptions.TrimEntries)));
        if (line.Contains('\t'))
            return new MatrixRow(Cells(line.Split('\t', StringSplitOptions.TrimEntries)));

        var sizes = words.SelectMany(word => word.Letters).Select(letter => letter.PointSize).Where(size => size > 0).ToList();
        var fontSize = sizes.Count > 0 ? sizes.OrderBy(size => size).ElementAt(sizes.Count / 2) : 10d;
        var threshold = fontSize * 0.8;

        var cells = new List<string>();
        var current = new StringBuilder();
        Word? previous = null;
        foreach (var word in words)
        {
            if (previous != null && word.BoundingBox.Left - previous.BoundingBox.Right > threshold)
            {
                cells.Add(current.ToString());
                current.Clear();
            }
            if (current.Length > 0)
                current.Append(' ');
            current.Append(word.Text);
            previous = word;
        }
        cells.Add(current.ToString());

        if (cells.Count >= 2)
            return new MatrixRow(Cells(cells));
        return new MatrixRow(
            Cells(line.Split(' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)),
            LooseSplit: true);
    }

    private static Cell[] Cells(IEnumerable<string> texts) => texts.Select(text => new Cell(text.Trim())).ToArray();

    private static ProductFileParseResult ParseMatrix(List<MatrixRow> matrix, ProductFileParseOptions options)
    {
        if (matrix.Count == 0)
            return new ProductFileParseResult { Rows = Array.Empty<ProductFileRow>() };

        // İÇE-03: başlık ilk satırla sınırlı değil; üstteki firma/liste başlıkları atlanır.
        int headerIndex;
        Dictionary<string, int>? map;
        if (options.HeaderRow is int headerRow)
        {
            if (headerRow < 0 || headerRow > matrix.Count)
                throw new ValidationException($"Başlık satırı 0 ile {matrix.Count} arasında olmalı.");
            headerIndex = headerRow - 1;
            map = headerIndex >= 0 ? MapHeader(matrix[headerIndex], strict: false) ?? new Dictionary<string, int>() : null;
        }
        else
        {
            (map, headerIndex) = FindHeader(matrix);
        }

        if (options.Columns is { Count: > 0 } columns)
        {
            map ??= new Dictionary<string, int>();
            foreach (var (field, column) in columns)
            {
                if (!Fields.Contains(field))
                    continue;
                if (column >= 0)
                    map[field] = column;
                else
                    map.Remove(field);
            }
        }

        var useMap = map is { Count: > 0 } && (map.ContainsKey("name") || map.ContainsKey("code"));
        var rows = new List<ProductFileRow>();
        for (var i = headerIndex + 1; i < matrix.Count && rows.Count < MaxRows; i++)
        {
            // Çok sayfalı PDF'lerde her sayfada tekrar eden başlık satırı ürün değildir.
            if (i != headerIndex && MapHeader(matrix[i], strict: true) != null)
                continue;
            if (IsSummaryRow(matrix[i]))
                continue;
            var parsed = !useMap || matrix[i].LooseSplit
                ? ParseLoose(matrix[i].Cells, i + 1)
                : ParseMapped(matrix[i].Cells, map!, i + 1);
            if (parsed != null)
                rows.Add(parsed);
        }

        return new ProductFileParseResult
        {
            Rows = rows,
            HeaderRow = headerIndex >= 0 ? headerIndex + 1 : null,
            HeaderCells = headerIndex >= 0 ? matrix[headerIndex].Cells.Select(c => c.Text).ToArray() : Array.Empty<string>(),
            Columns = useMap ? map! : new Dictionary<string, int>()
        };
    }

    private static (Dictionary<string, int>? Map, int Index) FindHeader(List<MatrixRow> matrix)
    {
        for (var i = 0; i < Math.Min(HeaderSearchRows, matrix.Count); i++)
        {
            if (MapHeader(matrix[i], strict: true) is { } map)
                return (map, i);
        }

        return (null, -1);
    }

    // strict (otomatik algılama): en az iki tanınan sütun başlığı (biri ad veya kod), hiçbir hücrede sayı yok
    // ("URUN FIYAT LISTESI 2026" başlık değildir) ve sütun bilgisi olmayan satırda tüm sözcükler tanınmalı.
    private static Dictionary<string, int>? MapHeader(MatrixRow row, bool strict)
    {
        var map = new Dictionary<string, int>();
        var nonEmpty = 0;
        for (var i = 0; i < row.Cells.Length; i++)
        {
            var text = row.Cells[i].Text;
            if (string.IsNullOrWhiteSpace(text))
                continue;
            nonEmpty++;
            if (row.Cells[i].Number != null || ParsePrice(text) != null)
            {
                if (strict)
                    return null;
                continue;
            }

            var field = HeaderField(NormalizeHeader(text));
            if (field != null && !map.ContainsKey(field))
                map[field] = i;
        }

        // Elle seçilen başlık satırında kısmi eşleme korunur (ör. yalnızca fiyat ve barkod tanındı;
        // kod/ad sütunu kullanıcı tarafından seçilir).
        if (!strict)
            return map;
        if (!map.ContainsKey("name") && !map.ContainsKey("code"))
            return null;
        if (map.Count < 2 || (row.LooseSplit && map.Count < nonEmpty))
            return null;
        return map;
    }

    // Etiket ("Toplam", "Genel Toplam:") ve ardından yalnızca tutar(lar): adında "Toplam" geçen ürün
    // satırı (kod + ad + fiyat) etiket bu listede olmadığı için etkilenmez.
    private static bool IsSummaryRow(MatrixRow row)
    {
        var texts = row.Cells.Select(c => c.Text).Where(t => !string.IsNullOrWhiteSpace(t)).ToList();
        var label = string.Join(' ', texts.TakeWhile(t => ParsePrice(t) == null));
        return label.Length > 0
            && SummaryLabels.Contains(NormalizeHeader(label))
            && texts.SkipWhile(t => ParsePrice(t) == null).All(t => ParsePrice(t) != null);
    }

    private static string? HeaderField(string key) =>
        CodeHeaders.Contains(key) ? "code"
        : NameHeaders.Contains(key) ? "name"
        : PriceHeaders.Contains(key) ? "price"
        : BarcodeHeaders.Contains(key) ? "barcode"
        : DescriptionHeaders.Contains(key) ? "description"
        : MinStockHeaders.Contains(key) ? "min"
        : CategoryHeaders.Contains(key) ? "category"
        : UnitHeaders.Contains(key) ? "unit"
        : null;

    // "Birim Fiyat (TL)" → "birim fiyat"; "Ürün Adı:" → "urun adi".
    private static string NormalizeHeader(string text)
    {
        var folded = Fold(text);
        var withoutParentheses = new StringBuilder();
        var depth = 0;
        foreach (var ch in folded)
        {
            if (ch == '(') { depth++; continue; }
            if (ch == ')') { depth = Math.Max(0, depth - 1); continue; }
            if (depth == 0)
                withoutParentheses.Append(char.IsLetterOrDigit(ch) ? ch : ' ');
        }

        return string.Join(' ', withoutParentheses.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static ProductFileRow? ParseMapped(Cell[] cells, Dictionary<string, int> map, int rowNumber)
    {
        var name = Read(cells, map, "name");
        var code = Read(cells, map, "code");
        var priceCell = ReadCell(cells, map, "price");
        if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(code) && string.IsNullOrWhiteSpace(priceCell?.Text))
            return null;

        // Fiyat sütunu varsa her satırda okunabilir bir fiyat beklenir; okunamayan fiyat sessizce
        // 0 TL olmasın, satır hatası olarak raporlansın (İÇE-05). Sütun hiç yoksa fiyat 0 kalır.
        var unitPrice = 0m;
        string? error = null;
        if (map.ContainsKey("price"))
            (unitPrice, error) = ResolvePrice(priceCell);

        return new ProductFileRow
        {
            RowNumber = rowNumber,
            Code = NullIfEmpty(code),
            Name = name ?? string.Empty,
            UnitPrice = unitPrice,
            Barcode = NullIfEmpty(Read(cells, map, "barcode")),
            Description = NullIfEmpty(Read(cells, map, "description")),
            MinStockLevel = ParseQuantity(ReadCell(cells, map, "min")),
            CategoryName = NullIfEmpty(Read(cells, map, "category")),
            UnitName = NullIfEmpty(Read(cells, map, "unit")),
            ParseError = error
        };
    }

    private static ProductFileRow? ParseLoose(Cell[] cells, int rowNumber)
    {
        var parts = cells
            .Where(c => !string.IsNullOrWhiteSpace(c.Text))
            .Select(c => c with { Text = c.Text.Trim() })
            .ToList();
        if (parts.Count == 0)
            return null;

        var priceIndex = -1;
        for (var i = parts.Count - 1; i >= 0; i--)
        {
            if ((parts[i].Number ?? ParsePrice(parts[i].Text)) is not null && LooksLikePrice(parts[i].Text))
            {
                priceIndex = i;
                break;
            }
        }

        // Başlıksız satırda fiyat bulunamazsa ürün 0 TL ile oluşmasın, satır hatası raporlansın (İÇE-05).
        decimal price = 0;
        var error = "Fiyat bulunamadı.";
        if (priceIndex >= 0)
        {
            (price, error) = ResolvePrice(parts[priceIndex]);
            parts.RemoveAt(priceIndex);
        }

        if (parts.Count == 0)
            return null;

        string? code = null;
        if (LooksLikeCode(parts[0].Text) && parts.Count > 1)
        {
            code = parts[0].Text;
            parts.RemoveAt(0);
        }

        // 12-14 haneli salt rakam (EAN-13, UPC-A, GTIN-14) ürün adına eklenmesin, barkod olarak alınsın.
        string? barcode = null;
        var barcodeIndex = parts.FindLastIndex(part => LooksLikeBarcode(part.Text));
        if (barcodeIndex >= 0 && parts.Count > 1)
        {
            barcode = parts[barcodeIndex].Text;
            parts.RemoveAt(barcodeIndex);
        }

        var name = string.Join(' ', parts.Select(part => part.Text)).Trim();
        if (string.IsNullOrWhiteSpace(name))
            return null;

        return new ProductFileRow
        {
            RowNumber = rowNumber,
            Code = code,
            Name = name,
            UnitPrice = price,
            Barcode = barcode,
            ParseError = error
        };
    }

    private static (decimal Price, string? Error) ResolvePrice(Cell? cell)
    {
        var text = cell?.Text.Trim() ?? string.Empty;
        if (text.Length == 0)
            return (0, "Fiyat boş.");
        if ((cell?.Number ?? ParsePrice(text)) is not { } price)
            return (0, $"Fiyat okunamadı: {text}");
        if (price < 0)
            return (0, $"Fiyat negatif olamaz: {text}");
        if (price > MaxUnitPrice)
            return (0, $"Fiyat çok büyük: {text}");
        return (price, null);
    }

    private static Cell? ReadCell(Cell[] cells, Dictionary<string, int> map, string key)
    {
        if (!map.TryGetValue(key, out var index) || index < 0 || index >= cells.Length)
            return null;
        return cells[index];
    }

    private static string? Read(Cell[] cells, Dictionary<string, int> map, string key)
        => ReadCell(cells, map, key)?.Text.Trim();

    private static string? NullIfEmpty(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool LooksLikeCode(string value)
    {
        if (value.Length is < 2 or > 50 || value.Any(char.IsWhiteSpace))
            return false;
        return value.All(c => char.IsLetterOrDigit(c) || c is '-' or '_' or '.' or '/');
    }

    private static bool LooksLikeBarcode(string value)
        => value.Length is >= 12 and <= 14 && value.All(char.IsAsciiDigit);

    private static bool LooksLikePrice(string value)
    {
        if (ParsePrice(value) is null)
            return false;
        var folded = Fold(value);
        if (folded.Contains("tl") || folded.Contains("try") || value.Contains('₺') || value.Contains(',') || value.Contains('.'))
            return value.Count(char.IsDigit) <= 12;
        return value.Count(char.IsDigit) is > 0 and <= 6;
    }

    public static decimal? ParsePrice(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var text = Fold(raw)
            .Replace("tl", "", StringComparison.Ordinal)
            .Replace("try", "", StringComparison.Ordinal)
            .Replace("₺", "", StringComparison.Ordinal)
            .Trim();
        if (text.Length == 0 || !text.Any(char.IsDigit))
            return null;

        var lastDot = text.LastIndexOf('.');
        var lastComma = text.LastIndexOf(',');
        if (lastDot >= 0 && lastComma >= 0)
        {
            text = lastComma > lastDot
                ? text.Replace(".", "", StringComparison.Ordinal).Replace(',', '.')
                : text.Replace(",", "", StringComparison.Ordinal);
        }
        else if (lastComma >= 0)
        {
            var fraction = text.Length - lastComma - 1;
            text = fraction is 1 or 2 || IsDecimalFraction(text, ',')
                ? text.Replace(',', '.')
                : text.Replace(",", "", StringComparison.Ordinal);
        }
        else if (lastDot >= 0 && text.Length - lastDot - 1 == 3 && text.Count(c => c == '.') == 1
                 && !IsDecimalFraction(text, '.'))
        {
            text = text.Replace(".", "", StringComparison.Ordinal);
        }

        return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var price)
            ? price
            : null;
    }

    // "0,125" / "0.125": tam kısmı sıfır olan tek ayırıcılı sayı binlik ayırıcı olamaz, ondalıktır.
    private static bool IsDecimalFraction(string text, char separator)
    {
        if (text.Count(c => c == separator) != 1)
            return false;
        var integerPart = text[..text.IndexOf(separator)].Trim().TrimStart('-', '+');
        return integerPart.All(c => c == '0');
    }

    // FON-18: minimum stok ondalıklı olabilir (12,5 m); fiyatla aynı biçimler okunur, 3 ondalığa yuvarlanır.
    private static decimal ParseQuantity(Cell? cell)
    {
        var value = cell?.Number ?? ParsePrice(cell?.Text);
        return value is > 0 and <= 999_999_999m ? decimal.Round(value.Value, Quantities.MaxDecimals) : 0;
    }

    private static string Fold(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var ch in value.Trim())
        {
            builder.Append(ch switch
            {
                'Ç' or 'ç' => 'c',
                'Ğ' or 'ğ' => 'g',
                'I' or 'İ' or 'ı' or 'i' => 'i',
                'Ö' or 'ö' => 'o',
                'Ş' or 'ş' => 's',
                'Ü' or 'ü' => 'u',
                _ => char.ToLowerInvariant(ch)
            });
        }
        return builder.ToString();
    }
}
