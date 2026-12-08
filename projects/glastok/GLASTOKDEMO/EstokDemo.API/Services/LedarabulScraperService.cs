using HtmlAgilityPack;
using EstokDemo.Application.DTOs;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using System.Security.Claims;

namespace EstokDemo.API.Services;

public class LedarabulScraperService
{
    // Configuration constants
    private const int HttpClientTimeoutSeconds = 30;
    private const int MaxConcurrentRequests = 3;
    private const int DefaultMinStockLevel = 10;

    private readonly HttpClient _httpClient;
    private readonly IProductRepository _productRepository;
    private readonly ICategoryRepository _categoryRepository;
    private readonly IStockMovementRepository _stockMovementRepository;
    private readonly IWarehouseRepository _warehouseRepository;
    private readonly IStockLevelRepository _stockLevelRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ApplicationDbContext _dbContext; // Per-iteration entity detach icin (audit fix: bkz. DetachIfTracked)
    private readonly ILogger<LedarabulScraperService> _logger;
    private readonly IHttpContextAccessor? _httpContextAccessor;
    private readonly IUrlValidationService _urlValidationService;

    public LedarabulScraperService(
        HttpClient httpClient,
        IProductRepository productRepository,
        ICategoryRepository categoryRepository,
        IStockMovementRepository stockMovementRepository,
        IWarehouseRepository warehouseRepository,
        IStockLevelRepository stockLevelRepository,
        IUnitOfWork unitOfWork,
        ApplicationDbContext dbContext,
        ILogger<LedarabulScraperService> logger,
        IUrlValidationService urlValidationService,
        IHttpContextAccessor? httpContextAccessor = null)
    {
        _httpClient = httpClient;
        _productRepository = productRepository;
        _categoryRepository = categoryRepository;
        _stockMovementRepository = stockMovementRepository;
        _warehouseRepository = warehouseRepository;
        _stockLevelRepository = stockLevelRepository;
        _unitOfWork = unitOfWork;
        _dbContext = dbContext;
        _logger = logger;
        _urlValidationService = urlValidationService;
        _httpContextAccessor = httpContextAccessor;

        _httpClient.DefaultRequestHeaders.Add("User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
        _httpClient.Timeout = TimeSpan.FromSeconds(HttpClientTimeoutSeconds);
    }

    public async Task<List<ProductDto>> ScrapeProductsAsync(string url)
    {
        // SSRF Protection: Validate URL before making request (async — sync sürümü thread pool'u yer).
        var (isValid, errorMessage) = await _urlValidationService.ValidateUrlAsync(url);
        if (!isValid)
        {
            throw new InvalidOperationException(errorMessage ?? "URL doğrulama hatası.");
        }

        try
        {
            _logger.LogInformation("Ürünler çekiliyor: {Url}", url);
            
            // HTTP response'u kontrol et
            var response = await _httpClient.GetAsync(url);
            if (!response.IsSuccessStatusCode)
            {
                var httpErrorMessage = $"URL'ye erişilemedi. Status Code: {(int)response.StatusCode} ({response.StatusCode}). URL'yi kontrol edin: {url}";
                _logger.LogWarning(httpErrorMessage);
                throw new HttpRequestException(httpErrorMessage);
            }
            
            var html = await response.Content.ReadAsStringAsync();
            var doc = new HtmlDocument();
            doc.LoadHtml(html);

            var products = new List<ProductDto>();

            // Tek ürün sayfası mı kontrol et (URL'de /urun/ varsa)
            if (url.Contains("/urun/", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation("Tek ürün sayfası tespit edildi");
                
                // GUVENLIK: Ucuncu-parti HTML icerigi (CSRF token, e-mail, affiliate URL)
                // Information sink'ine kacmasin diye Debug'a indirildi ve gate'lendi.
                if (_logger.IsEnabled(LogLevel.Debug))
                {
                    var htmlPreview = html.Length > 2000 ? html.Substring(0, 2000) : html;
                    _logger.LogDebug("HTML önizleme (ilk 2000 karakter): {Html}", htmlPreview);
                }
                
                // Debug: product_title içeren tüm elementleri bul
                var allProductTitleElements = doc.DocumentNode.SelectNodes("//*[contains(@class, 'product_title')]");
                if (allProductTitleElements != null)
                {
                    _logger.LogInformation("Toplam {Count} product_title class'lı element bulundu", allProductTitleElements.Count);
                    foreach (var elem in allProductTitleElements)
                    {
                        var text = elem.InnerText?.Trim() ?? "";
                        var tag = elem.Name;
                        var className = elem.GetAttributeValue("class", "");
                        _logger.LogInformation("Product_title element: Tag={Tag}, Text='{Text}', Class='{Class}'", 
                            tag, text, className);
                    }
                }
                else
                {
                    _logger.LogWarning("product_title class'lı element bulunamadı!");
                }
                
                var singleProduct = ExtractSingleProduct(doc.DocumentNode);
                if (singleProduct != null)
                {
                    products.Add(singleProduct);
                }
                return products;
            }

            // Kategori/Liste sayfası - önce ürün linklerini bul, sonra her birine git
            _logger.LogInformation("Kategori sayfası tespit edildi. Ürün linkleri aranıyor...");
            
            // WooCommerce ve benzeri sistemlerde ürün linkleri genellikle şu şekilde olur:
            var productLinks = doc.DocumentNode.SelectNodes("//a[contains(@href, '/urun/')]")
                ?? doc.DocumentNode.SelectNodes("//a[contains(@href, '/product/')]")
                ?? doc.DocumentNode.SelectNodes("//a[contains(@class, 'product')]")
                ?? doc.DocumentNode.SelectNodes("//a[contains(@class, 'woocommerce-LoopProduct-link')]")
                ?? doc.DocumentNode.SelectNodes("//li[contains(@class, 'product')]//a[@href]")
                ?? doc.DocumentNode.SelectNodes("//article[contains(@class, 'product')]//a[@href]")
                ?? doc.DocumentNode.SelectNodes("//div[contains(@class, 'product')]//a[@href]");

            if (productLinks != null && productLinks.Count > 0)
            {
                _logger.LogInformation("{Count} ürün linki bulundu", productLinks.Count);
                
                // Benzersiz URL'leri topla
                var uniqueUrls = new HashSet<string>();
                var baseUri = new Uri(url);
                
                foreach (var link in productLinks)
                {
                    var href = link.GetAttributeValue("href", "");
                    if (!string.IsNullOrEmpty(href))
                    {
                        try
                        {
                            // Göreli URL'leri mutlak URL'ye çevir
                            if (Uri.TryCreate(baseUri, href, out Uri? absoluteUri) && absoluteUri != null)
                            {
                                var fullUrl = absoluteUri.ToString();
                                // Sadece /urun/ içeren linkleri al (kategori sayfalarını hariç tut)
                                if (fullUrl.Contains("/urun/") && !fullUrl.Contains("/urun-kategori/"))
                                {
                                    uniqueUrls.Add(fullUrl);
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger.LogWarning(ex, "URL parse edilirken hata: {Href}", href);
                        }
                    }
                }

                _logger.LogInformation("{Count} benzersiz ürün URL'si bulundu", uniqueUrls.Count);

                // Her ürün sayfasına git ve bilgilerini al — istek iptal edilirse semaphore beklemesi de iptal olur.
                var requestCt = _httpContextAccessor?.HttpContext?.RequestAborted ?? CancellationToken.None;
                // ASYNC-FIX: 'using' so the per-call SemaphoreSlim is deterministically
                // disposed once Task.WhenAll resolves; previous code leaked a fresh
                // semaphore on every scrape call and relied on GC, which only works
                // if AvailableWaitHandle was never read.
                using var semaphore = new SemaphoreSlim(MaxConcurrentRequests, MaxConcurrentRequests);
                var tasks = uniqueUrls.Select(async productUrl =>
                {
                    await semaphore.WaitAsync(requestCt);
                    try
                    {
                        _logger.LogInformation("Ürün çekiliyor: {Url}", productUrl);
                        var productResponse = await _httpClient.GetAsync(productUrl, requestCt);
                        if (productResponse.IsSuccessStatusCode)
                        {
                            var productHtml = await productResponse.Content.ReadAsStringAsync(requestCt);
                            var productDoc = new HtmlDocument();
                            productDoc.LoadHtml(productHtml);

                            var singleProduct = ExtractSingleProduct(productDoc.DocumentNode);
                            if (singleProduct != null)
                            {
                                return singleProduct;
                            }
                        }
                        else
                        {
                            _logger.LogWarning("Ürün sayfasına erişilemedi: {Url}, Status: {Status}",
                                productUrl, productResponse.StatusCode);
                        }
                    }
                    catch (OperationCanceledException) when (requestCt.IsCancellationRequested)
                    {
                        // Caller iptal etti — sessizce çık.
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Ürün çekilirken hata: {Url}", productUrl);
                    }
                    finally
                    {
                        // Tasks that threw OCE in WaitAsync(requestCt) before acquiring
                        // never enter this finally for that task (the await throws
                        // outside the try block), so this Release is balanced with the
                        // Wait above.
                        semaphore.Release();
                    }
                    return null;
                });

                var scrapedProducts = await Task.WhenAll(tasks);
                products.AddRange(scrapedProducts.Where(p => p != null)!);
                
                _logger.LogInformation("Toplam {Count} ürün başarıyla çekildi", products.Count);
                return products;
            }

            // Alternatif: Sayfadaki ürün kartlarını direkt parse et (daha hızlı ama daha az bilgi)
            _logger.LogInformation("Ürün linkleri bulunamadı veya yeterli değil, ürün kartları parse ediliyor...");
            
            var productNodes = doc.DocumentNode.SelectNodes("//li[contains(@class, 'product')]")
                ?? doc.DocumentNode.SelectNodes("//article[contains(@class, 'product')]")
                ?? doc.DocumentNode.SelectNodes("//div[contains(@class, 'product')]")
                ?? doc.DocumentNode.SelectNodes("//div[contains(@class, 'product-item')]")
                ?? doc.DocumentNode.SelectNodes("//div[contains(@class, 'woocommerce-loop-product')]")
                ?? doc.DocumentNode.SelectNodes("//div[contains(@class, 'item')]")
                ?? doc.DocumentNode.SelectNodes("//div[contains(@class, 'card')]")
                ?? doc.DocumentNode.SelectNodes("//div[contains(@class, 'urun')]");

            if (productNodes == null || productNodes.Count == 0)
            {
                _logger.LogWarning("Ürün elementleri bulunamadı. Sayfa yapısını kontrol edin.");
                
                // Debug: Tüm linkleri logla
                var links = doc.DocumentNode.SelectNodes("//a[@href]");
                if (links != null)
                {
                    _logger.LogInformation("Sayfada {Count} link bulundu", links.Count);
                    var productRelatedLinks = links.Where(l => 
                    {
                        var href = l.GetAttributeValue("href", "");
                        return href.Contains("/urun/") || href.Contains("/product/");
                    }).Take(10);
                    foreach (var link in productRelatedLinks)
                    {
                        _logger.LogInformation("Ürün linki: {Href}", link.GetAttributeValue("href", ""));
                    }
                }
                
                return products;
            }

            _logger.LogInformation("{Count} ürün elementi bulundu. İlk ürünün HTML yapısı analiz ediliyor...", productNodes.Count);
            
            // İlk ürünün HTML yapısını logla (debug için)
            if (productNodes.Count > 0)
            {
                var firstProduct = productNodes[0];
                if (_logger.IsEnabled(LogLevel.Debug))
                {
                    var innerHtml = firstProduct.InnerHtml ?? string.Empty;
                    var firstProductHtml = innerHtml.Length > 500
                        ? innerHtml.Substring(0, 500)
                        : innerHtml;
                    _logger.LogDebug("İlk ürün HTML örneği: {Html}", firstProductHtml);
                }
                
                // İlk ürünün içindeki tüm linkleri bul
                var firstProductLinks = firstProduct.SelectNodes(".//a[@href]");
                if (firstProductLinks != null)
                {
                    _logger.LogInformation("İlk ürün içinde {Count} link bulundu", firstProductLinks.Count);
                    foreach (var link in firstProductLinks.Take(3))
                    {
                        var linkHref = link.GetAttributeValue("href", "") ?? string.Empty;
                        var linkText = link.InnerText?.Trim() ?? string.Empty;
                        if (!string.IsNullOrEmpty(linkText))
                        {
                            _logger.LogInformation("  -> Link: {Href}, Text: {Text}", linkHref, linkText);
                        }
                    }
                }
            }

            foreach (var node in productNodes)
            {
                try
                {
                    var product = ExtractProduct(node);
                    if (product != null && !string.IsNullOrEmpty(product.Name))
                    {
                        products.Add(product);
                        _logger.LogInformation("Ürün başarıyla çıkarıldı: {Name}, Fiyat: {Price}", product.Name, product.UnitPrice);
                    }
                    else
                    {
                        // GUVENLIK: Uretim Information sink'ine ucuncu-parti HTML payload'i
                        // sizmasin — Debug'a indirildi ve gate'lendi. Warning olayini payload'siz birak.
                        _logger.LogWarning("Ürün çıkarılamadı - ürün adı bulunamadı.");
                        if (_logger.IsEnabled(LogLevel.Debug))
                        {
                            var nodeHtml = node.InnerHtml ?? string.Empty;
                            _logger.LogDebug("Cikarilamayan urun HTML yapisi: {Html}",
                                nodeHtml.Length > 200 ? nodeHtml.Substring(0, 200) : nodeHtml);
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Ürün parse edilirken hata oluştu");
                }
            }
            
            _logger.LogInformation("Toplam {Count} ürün başarıyla parse edildi", products.Count);

            return products;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Web scraping sırasında hata oluştu: {Url}", url);
            throw;
        }
    }

    private ProductDto? ExtractSingleProduct(HtmlNode documentNode)
    {
        try
        {
            _logger.LogInformation("Tek ürün bilgileri çıkarılıyor");

            // Sayfa JavaScript ile yükleniyor, meta tag'lerden ve title'dan bilgi al
            string? name = null;
            
            // Title tag'inden al (örn: "COLORLIGHT 5A75E Receiver Kartı - Led Ara Bul")
            var titleNode = documentNode.SelectSingleNode("//title");
            if (titleNode != null)
            {
                var titleText = titleNode.InnerText?.Trim();
                if (!string.IsNullOrWhiteSpace(titleText))
                {
                    // " - Led Ara Bul" veya benzeri suffix'leri temizle
                    name = titleText.Split(new[] { " - ", " | " }, StringSplitOptions.RemoveEmptyEntries)[0].Trim();
                    _logger.LogInformation("Title'dan ürün adı alındı: {Name}", name);
                }
            }
            
            // Eğer title'dan alınamadıysa, og:title meta tag'inden al
            if (string.IsNullOrWhiteSpace(name))
            {
                var ogTitleNode = documentNode.SelectSingleNode("//meta[@property='og:title']");
                if (ogTitleNode != null)
                {
                    var ogTitle = ogTitleNode.GetAttributeValue("content", "");
                    if (!string.IsNullOrWhiteSpace(ogTitle))
                    {
                        name = ogTitle.Split(new[] { " - ", " | " }, StringSplitOptions.RemoveEmptyEntries)[0].Trim();
                        _logger.LogInformation("og:title'dan ürün adı alındı: {Name}", name);
                    }
                }
            }
            
            // Son çare: product_title class'ına sahip elementleri ara (JavaScript yüklenmişse)
            if (string.IsNullOrWhiteSpace(name))
            {
                var productTitleNodes = documentNode.SelectNodes("//*[contains(@class, 'product_title')]");
                if (productTitleNodes != null && productTitleNodes.Count > 0)
                {
                    foreach (var node in productTitleNodes)
                    {
                        var text = node.InnerText?.Trim();
                        if (!string.IsNullOrWhiteSpace(text))
                        {
                            name = text;
                            _logger.LogInformation("Product_title class'lı element bulundu: {Text}", text);
                            break;
                        }
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                _logger.LogWarning("Ürün adı bulunamadı. HTML yapısını kontrol edin.");
                
                // Debug: Tüm H1 ve H2 tag'lerini logla
                var allH1 = documentNode.SelectNodes("//h1");
                var allH2 = documentNode.SelectNodes("//h2");
                
                if (allH1 != null)
                {
                    _logger.LogInformation("Toplam {Count} H1 bulundu", allH1.Count);
                    foreach (var h1 in allH1)
                    {
                        var h1Text = h1.InnerText?.Trim() ?? "";
                        var h1Class = h1.GetAttributeValue("class", "");
                        _logger.LogInformation("H1: '{Text}' | Class: '{Class}'", h1Text, h1Class);
                    }
                }
                
                if (allH2 != null)
                {
                    _logger.LogInformation("Toplam {Count} H2 bulundu", allH2.Count);
                    foreach (var h2 in allH2)
                    {
                        var h2Text = h2.InnerText?.Trim() ?? "";
                        var h2Class = h2.GetAttributeValue("class", "");
                        _logger.LogInformation("H2: '{Text}' | Class: '{Class}'", h2Text, h2Class);
                    }
                }
                
                // Debug: Summary div içindeki tüm elementleri kontrol et
                var summaryDivs = documentNode.SelectNodes("//div[contains(@class, 'summary')]");
                if (summaryDivs != null)
                {
                    _logger.LogInformation("Toplam {Count} summary div bulundu", summaryDivs.Count);
                    foreach (var div in summaryDivs)
                    {
                        var divClass = div.GetAttributeValue("class", "");
                        _logger.LogInformation("Summary div Class: '{Class}'", divClass);
                        
                        // İçindeki tüm başlıkları bul
                        var headings = div.SelectNodes(".//h1 | .//h2 | .//h3");
                        if (headings != null)
                        {
                            foreach (var heading in headings)
                            {
                                var tagName = heading.Name;
                                var headingText = heading.InnerText?.Trim() ?? "";
                                var headingClass = heading.GetAttributeValue("class", "");
                                _logger.LogInformation("  -> {Tag}: '{Text}' | Class: '{Class}'", 
                                    tagName, headingText, headingClass);
                            }
                        }
                        
                        // Product title class'ına sahip elementleri bul
                        var productTitleElements = div.SelectNodes(".//*[contains(@class, 'product_title')]");
                        if (productTitleElements != null)
                        {
                            foreach (var elem in productTitleElements)
                            {
                                var elemText = elem.InnerText?.Trim() ?? "";
                                var elemClass = elem.GetAttributeValue("class", "");
                                _logger.LogInformation("  -> Product Title Element: '{Text}' | Class: '{Class}'", 
                                    elemText, elemClass);
                            }
                        }
                    }
                }
                
                return null;
            }

            _logger.LogInformation("Ürün adı bulundu: {Name}", name);

            // Ürün kodu - URL'den veya meta tag'den veya isimden
            var code = ExtractText(documentNode, "//span[@class='product-code']")
                ?? ExtractText(documentNode, "//span[@class='sku']")
                ?? ExtractText(documentNode, "//span[contains(@class, 'sku')]")
                ?? ExtractAttribute(documentNode.SelectSingleNode("//meta[@property='product:sku']"), "content")
                ?? GenerateCodeFromName(name);

            // Fiyat - önce JSON-LD'den, sonra HTML'den al
            var price = ExtractPriceFromJsonLd(documentNode) 
                ?? ExtractSingleProductPrice(documentNode);
            _logger.LogInformation("Fiyat bulundu: {Price}", price);
            
            // Stok bilgisi - JSON-LD'den veya varsayılan değer
            var stockQuantity = ExtractStockFromJsonLd(documentNode) ?? 0;

            // Açıklama - önce meta tag'lerden al (JavaScript yüklenmişse HTML'den al)
            var description = ExtractAttribute(documentNode.SelectSingleNode("//meta[@property='og:description']"), "content")
                ?? ExtractAttribute(documentNode.SelectSingleNode("//meta[@name='description']"), "content")
                ?? ExtractText(documentNode, "//div[contains(@class, 'woocommerce-product-details__short-description')]")
                ?? ExtractText(documentNode, "//div[contains(@class, 'description')]")
                ?? ExtractText(documentNode, "//div[@class='description woocommerce-product-details__short-description']");

            _logger.LogInformation("Ürün çıkarıldı: {Name}, Fiyat: {Price}, Stok: {Stock}, Açıklama: {Description}", 
                name, price, stockQuantity, description != null && description.Length > 50 ? description.Substring(0, 50) : description);

            return new ProductDto
            {
                Code = SanitizeText(code, 50),
                Name = SanitizeText(name, 200),
                Description = SanitizeText(description, 500),
                UnitPrice = price,
                MinStockLevel = DefaultMinStockLevel,
                StockQuantity = stockQuantity,
                IsActive = true
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Tek ürün extract edilirken hata: {Message}", ex.Message);
            return null;
        }
    }

    /// <summary>
    /// Scraper output sanitizer — HTML tag'leri at, kontrol karakterlerini temizle, uzunluk
    /// sınırı uygula. Scraped içerik DB'ye ve CSV'ye gittigi icin XSS / format injection
    /// vektörlerine karşı savunma katmanı.
    /// </summary>
    private static string? SanitizeText(string? input, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(input)) return input;

        // Pre-decoded HTML tag kalıntılarını temizle.
        var cleaned = System.Text.RegularExpressions.Regex.Replace(
            input, "<[^>]+>", string.Empty);

        // Sıfır-genişlikli karakter ve kontrol karakterlerini kaldır (Tab/CR/LF haricinde).
        var sb = new System.Text.StringBuilder(cleaned.Length);
        foreach (var ch in cleaned)
        {
            if (char.IsControl(ch) && ch != '\t' && ch != '\r' && ch != '\n') continue;
            sb.Append(ch);
        }

        var result = sb.ToString().Trim();
        return result.Length > maxLength ? result.Substring(0, maxLength) : result;
    }

    private decimal ExtractSingleProductPrice(HtmlNode documentNode)
    {
        // Önce meta tag'lerden fiyat al
        var metaPrice = ExtractAttribute(documentNode.SelectSingleNode("//meta[@property='product:price:amount']"), "content")
            ?? ExtractAttribute(documentNode.SelectSingleNode("//meta[@name='price']"), "content");
        if (!string.IsNullOrEmpty(metaPrice))
        {
            var price = ParsePrice(metaPrice);
            if (price > 0)
            {
                _logger.LogInformation("Meta tag'den fiyat bulundu: {Price}", price);
                return price;
            }
        }

        // Önce güncel fiyatı (ins tag içindeki) al
        var currentPriceNode = documentNode.SelectSingleNode("//p[contains(@class, 'price')]//ins//span[contains(@class, 'woocommerce-Price-amount')]");
        if (currentPriceNode != null)
        {
            var priceText = currentPriceNode.InnerText?.Trim();
            if (!string.IsNullOrEmpty(priceText))
            {
                var price = ParsePrice(priceText);
                if (price > 0)
                {
                    _logger.LogInformation("HTML'den fiyat bulundu (ins): {Price}", price);
                    return price;
                }
            }
        }

        // Alternatif: sadece ins tag içindeki fiyat
        var insPriceNode = documentNode.SelectSingleNode("//p[contains(@class, 'price')]//ins");
        if (insPriceNode != null)
        {
            var priceText = insPriceNode.InnerText?.Trim();
            if (!string.IsNullOrEmpty(priceText))
            {
                var price = ParsePrice(priceText);
                if (price > 0)
                {
                    _logger.LogInformation("HTML'den fiyat bulundu (ins genel): {Price}", price);
                    return price;
                }
            }
        }

        // Son çare: genel fiyat extractor'ı kullan
        var fallbackPrice = ExtractPriceFromDocument(documentNode);
        if (fallbackPrice > 0)
        {
            _logger.LogInformation("Genel fiyat extractor'dan fiyat bulundu: {Price}", fallbackPrice);
        }
        return fallbackPrice;
    }

    private decimal? ExtractPriceFromJsonLd(HtmlNode documentNode)
    {
        try
        {
            // JSON-LD script tag'lerini bul
            var jsonLdScripts = documentNode.SelectNodes("//script[@type='application/ld+json']");
            if (jsonLdScripts == null)
                return null;

            foreach (var script in jsonLdScripts)
            {
                var jsonText = script.InnerText?.Trim();
                if (string.IsNullOrWhiteSpace(jsonText))
                    continue;

                try
                {
                    // JSON'u parse et
                    using var doc = System.Text.Json.JsonDocument.Parse(jsonText);
                    var root = doc.RootElement;

                    // @graph array'ini kontrol et
                    if (root.TryGetProperty("@graph", out var graph))
                    {
                        foreach (var item in graph.EnumerateArray())
                        {
                            // Product type'ını bul
                            if (item.TryGetProperty("@type", out var type) && 
                                (type.GetString() == "Product" || type.GetString() == "ProductModel"))
                            {
                                // offers içinden price al
                                if (item.TryGetProperty("offers", out var offers))
                                {
                                    if (offers.ValueKind == System.Text.Json.JsonValueKind.Object)
                                    {
                                        if (offers.TryGetProperty("price", out var price))
                                        {
                                            if (price.ValueKind == System.Text.Json.JsonValueKind.String)
                                            {
                                                var priceStr = price.GetString();
                                                if (decimal.TryParse(priceStr, System.Globalization.NumberStyles.Any, 
                                                    System.Globalization.CultureInfo.InvariantCulture, out var priceValue))
                                                {
                                                    _logger.LogInformation("JSON-LD'den fiyat bulundu: {Price}", priceValue);
                                                    return priceValue;
                                                }
                                            }
                                            else if (price.ValueKind == System.Text.Json.JsonValueKind.Number)
                                            {
                                                var priceValue = price.GetDecimal();
                                                _logger.LogInformation("JSON-LD'den fiyat bulundu: {Price}", priceValue);
                                                return priceValue;
                                            }
                                        }
                                    }
                                    else if (offers.ValueKind == System.Text.Json.JsonValueKind.Array)
                                    {
                                        foreach (var offer in offers.EnumerateArray())
                                        {
                                            if (offer.TryGetProperty("price", out var price))
                                            {
                                                if (price.ValueKind == System.Text.Json.JsonValueKind.String)
                                                {
                                                    var priceStr = price.GetString();
                                                    if (decimal.TryParse(priceStr, System.Globalization.NumberStyles.Any, 
                                                        System.Globalization.CultureInfo.InvariantCulture, out var priceValue))
                                                    {
                                                        _logger.LogInformation("JSON-LD'den fiyat bulundu: {Price}", priceValue);
                                                        return priceValue;
                                                    }
                                                }
                                                else if (price.ValueKind == System.Text.Json.JsonValueKind.Number)
                                                {
                                                    var priceValue = price.GetDecimal();
                                                    _logger.LogInformation("JSON-LD'den fiyat bulundu: {Price}", priceValue);
                                                    return priceValue;
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                    // Direkt Product type'ı kontrol et
                    else if (root.TryGetProperty("@type", out var rootType) && 
                             (rootType.GetString() == "Product" || rootType.GetString() == "ProductModel"))
                    {
                        if (root.TryGetProperty("offers", out var offers))
                        {
                            // offers bir object olabilir
                            if (offers.ValueKind == System.Text.Json.JsonValueKind.Object)
                            {
                                if (offers.TryGetProperty("price", out var price))
                                {
                                    if (price.ValueKind == System.Text.Json.JsonValueKind.String)
                                    {
                                        var priceStr = price.GetString();
                                        if (decimal.TryParse(priceStr, System.Globalization.NumberStyles.Any, 
                                            System.Globalization.CultureInfo.InvariantCulture, out var priceValue))
                                        {
                                            _logger.LogInformation("JSON-LD'den fiyat bulundu: {Price}", priceValue);
                                            return priceValue;
                                        }
                                    }
                                    else if (price.ValueKind == System.Text.Json.JsonValueKind.Number)
                                    {
                                        var priceValue = price.GetDecimal();
                                        _logger.LogInformation("JSON-LD'den fiyat bulundu: {Price}", priceValue);
                                        return priceValue;
                                    }
                                }
                            }
                            // offers bir array olabilir
                            else if (offers.ValueKind == System.Text.Json.JsonValueKind.Array)
                            {
                                foreach (var offer in offers.EnumerateArray())
                                {
                                    if (offer.TryGetProperty("price", out var price))
                                    {
                                        if (price.ValueKind == System.Text.Json.JsonValueKind.String)
                                        {
                                            var priceStr = price.GetString();
                                            if (decimal.TryParse(priceStr, System.Globalization.NumberStyles.Any, 
                                                System.Globalization.CultureInfo.InvariantCulture, out var priceValue))
                                            {
                                                _logger.LogInformation("JSON-LD'den fiyat bulundu: {Price}", priceValue);
                                                return priceValue;
                                            }
                                        }
                                        else if (price.ValueKind == System.Text.Json.JsonValueKind.Number)
                                        {
                                            var priceValue = price.GetDecimal();
                                            _logger.LogInformation("JSON-LD'den fiyat bulundu: {Price}", priceValue);
                                            return priceValue;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "JSON-LD parse edilirken hata");
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "JSON-LD'den fiyat çıkarılırken hata");
        }

        return null;
    }

    private int? ExtractStockFromJsonLd(HtmlNode documentNode)
    {
        try
        {
            // JSON-LD script tag'lerini bul
            var jsonLdScripts = documentNode.SelectNodes("//script[@type='application/ld+json']");
            if (jsonLdScripts == null)
                return null;

            foreach (var script in jsonLdScripts)
            {
                var jsonText = script.InnerText?.Trim();
                if (string.IsNullOrWhiteSpace(jsonText))
                    continue;

                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(jsonText);
                    var root = doc.RootElement;

                    // @graph array'ini kontrol et
                    if (root.TryGetProperty("@graph", out var graph))
                    {
                        foreach (var item in graph.EnumerateArray())
                        {
                            if (item.TryGetProperty("@type", out var type) && 
                                (type.GetString() == "Product" || type.GetString() == "ProductModel"))
                            {
                                // availability veya inventoryLevel kontrol et
                                if (item.TryGetProperty("offers", out var offers))
                                {
                                    if (offers.ValueKind == System.Text.Json.JsonValueKind.Object)
                                    {
                                        if (offers.TryGetProperty("availability", out var availability))
                                        {
                                            var availStr = availability.GetString();
                                            // "InStock" ise stok var, "OutOfStock" ise stok yok
                                            if (availStr?.Contains("InStock", StringComparison.OrdinalIgnoreCase) == true)
                                            {
                                                // Stok miktarı belirtilmemişse varsayılan değer
                                                return 100; // Varsayılan stok miktarı
                                            }
                                        }
                                    }
                                }
                                
                                // inventoryLevel kontrol et
                                if (item.TryGetProperty("inventoryLevel", out var inventoryLevel))
                                {
                                    if (inventoryLevel.TryGetProperty("value", out var value))
                                    {
                                        if (value.ValueKind == System.Text.Json.JsonValueKind.Number)
                                        {
                                            var stockValue = value.GetInt32();
                                            _logger.LogInformation("JSON-LD'den stok bulundu: {Stock}", stockValue);
                                            return stockValue;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "JSON-LD parse edilirken hata (stok)");
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "JSON-LD'den stok çıkarılırken hata");
        }

        return null;
    }

    private decimal ParsePrice(string priceText)
    {
        if (string.IsNullOrEmpty(priceText))
            return 0;

        // Fiyatı temizle: "₺778,70" -> 778.70
        priceText = priceText
            .Replace("TL", "", StringComparison.OrdinalIgnoreCase)
            .Replace("₺", "")
            .Replace("$", "")
            .Replace("€", "")
            .Replace(" ", "")
            .Trim();

        // Türk lirası formatı: 778,70 -> 778.70
        if (priceText.Contains(','))
        {
            priceText = priceText.Replace(".", "").Replace(",", ".");
        }

        // Sadece sayıları al
        var numbersOnly = Regex.Replace(priceText, @"[^\d.]", "");
        
        if (decimal.TryParse(numbersOnly, System.Globalization.NumberStyles.Any, 
            System.Globalization.CultureInfo.InvariantCulture, out var price))
        {
            return price;
        }

        return 0;
    }

    private decimal ExtractPriceFromDocument(HtmlNode documentNode)
    {
        // Farklı fiyat selector'larını dene (XPath kullan)
        var priceText = ExtractText(documentNode, "//p[contains(@class, 'price')]")
            ?? ExtractText(documentNode, "//span[contains(@class, 'price')]")
            ?? ExtractText(documentNode, "//div[contains(@class, 'price')]")
            ?? ExtractText(documentNode, "//span[contains(@class, 'product-price')]")
            ?? ExtractText(documentNode, "//span[contains(@class, 'woocommerce-Price-amount')]")
            ?? ExtractText(documentNode, "//span[contains(@class, 'fiyat')]")
            ?? ExtractAttribute(documentNode.SelectSingleNode("//meta[@property='product:price:amount']"), "content");

        return ParsePrice(priceText ?? string.Empty);
    }

    private ProductDto? ExtractProduct(HtmlNode node)
    {
        try
        {
            // Ürün adı - WooCommerce ve benzeri sistemler için selector'lar
            var name = ExtractText(node, ".//h2[contains(@class, 'woocommerce-loop-product__title')]")
                ?? ExtractText(node, ".//h2[contains(@class, 'product-title')]")
                ?? ExtractText(node, ".//h3[contains(@class, 'product-title')]")
                ?? ExtractText(node, ".//h2[contains(@class, 'product-name')]")
                ?? ExtractText(node, ".//a[contains(@class, 'woocommerce-LoopProduct-link')]//h2")
                ?? ExtractText(node, ".//a[contains(@class, 'woocommerce-LoopProduct-link')]//h3")
                ?? ExtractText(node, ".//h2")
                ?? ExtractText(node, ".//h3")
                ?? ExtractText(node, ".//*[contains(@class, 'title')]")
                ?? ExtractText(node, ".//*[contains(@class, 'name')]");

            // Eğer hala bulunamadıysa, link içindeki text'i al
            if (string.IsNullOrWhiteSpace(name))
            {
                var linkNode = node.SelectSingleNode(".//a[contains(@href, '/urun/')]");
                if (linkNode != null)
                {
                    name = linkNode.InnerText?.Trim();
                    // Eğer link içinde başka elementler varsa, sadece text'i al
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        // Tüm alt elementleri kaldır ve sadece direkt text'i al
                        var clonedLink = linkNode.Clone();
                        foreach (var child in clonedLink.ChildNodes.ToList())
                        {
                            if (child.NodeType != HtmlAgilityPack.HtmlNodeType.Text)
                            {
                                child.Remove();
                            }
                        }
                        name = clonedLink.InnerText?.Trim();
                    }
                }
            }

            // Son çare: title attribute'undan al
            if (string.IsNullOrWhiteSpace(name))
            {
                var linkNode = node.SelectSingleNode(".//a[contains(@href, '/urun/')]");
                if (linkNode != null)
                {
                    name = linkNode.GetAttributeValue("title", "")?.Trim();
                }
            }

            // En son çare: data attribute'larından al
            if (string.IsNullOrWhiteSpace(name))
            {
                name = ExtractAttribute(node, "data-product-name")
                    ?? ExtractAttribute(node, "data-title");
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                // GUVENLIK: Ucuncu-parti HTML payload'i Information seviyesinde sink'lere sizmasin.
                _logger.LogWarning("Ürün adı bulunamadı.");
                if (_logger.IsEnabled(LogLevel.Debug))
                {
                    _logger.LogDebug("Urun adi bulunamayan node HTML: {Html}",
                        node.InnerHtml?.Length > 300 ? node.InnerHtml.Substring(0, 300) : node.InnerHtml);
                }
                return null;
            }

            // Ürün kodu - URL'den, data attribute'undan veya isimden
            var code = ExtractAttribute(node, "data-product-id")
                ?? ExtractAttribute(node, "data-id")
                ?? ExtractText(node, ".//span[contains(@class, 'product-code')]")
                ?? ExtractText(node, ".//span[contains(@class, 'sku')]")
                ?? ExtractText(node, ".//span[contains(@class, 'woocommerce-loop-product__sku')]");

            // URL'den kod çıkarmayı dene
            if (string.IsNullOrWhiteSpace(code))
            {
                var linkNode = node.SelectSingleNode(".//a[contains(@href, '/urun/')]");
                if (linkNode != null)
                {
                    var href = linkNode.GetAttributeValue("href", "");
                    if (!string.IsNullOrEmpty(href))
                    {
                        // URL'den son kısmı al (örn: /urun/urun-kodu/)
                        var urlParts = href.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                        var lastPart = urlParts.LastOrDefault();
                        if (!string.IsNullOrEmpty(lastPart))
                        {
                            code = lastPart;
                        }
                    }
                }
            }

            if (string.IsNullOrWhiteSpace(code))
            {
                code = GenerateCodeFromName(name);
            }

            // Fiyat - WooCommerce için özel selector'lar
            var price = ExtractPriceFromProductCard(node);

            // Açıklama
            var description = ExtractText(node, ".//div[contains(@class, 'product-description')]")
                ?? ExtractText(node, ".//div[contains(@class, 'description')]")
                ?? ExtractText(node, ".//p[contains(@class, 'description')]")
                ?? ExtractText(node, ".//p");

            return new ProductDto
            {
                Code = SanitizeText(code, 50),
                Name = SanitizeText(name, 200),
                Description = SanitizeText(description, 500),
                UnitPrice = price,
                MinStockLevel = DefaultMinStockLevel,
                StockQuantity = 0,
                IsActive = true
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ürün extract edilirken hata");
            return null;
        }
    }

    private decimal ExtractPriceFromProductCard(HtmlNode node)
    {
        // WooCommerce için özel fiyat selector'ları
        var priceText = ExtractText(node, ".//span[contains(@class, 'woocommerce-Price-amount')]")
            ?? ExtractText(node, ".//span[contains(@class, 'price')]//span[contains(@class, 'woocommerce-Price-amount')]")
            ?? ExtractText(node, ".//span[contains(@class, 'amount')]")
            ?? ExtractText(node, ".//div[contains(@class, 'price')]")
            ?? ExtractText(node, ".//p[contains(@class, 'price')]")
            ?? ExtractText(node, ".//span[contains(@class, 'product-price')]")
            ?? ExtractText(node, ".//span[contains(@class, 'fiyat')]");

        return ParsePrice(priceText ?? string.Empty);
    }

    private string? ExtractText(HtmlNode node, string selector)
    {
        try
        {
            var selectedNode = node.SelectSingleNode(selector);
            if (selectedNode != null)
            {
                var text = selectedNode.InnerText?.Trim();
                if (!string.IsNullOrEmpty(text))
                {
                    return WebUtility.HtmlDecode(text);
                }
            }
        }
        catch (System.Xml.XPath.XPathException ex)
        {
            _logger.LogDebug(ex, "Gecersiz XPath selector: {Selector}", selector);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "ExtractText hatasi: {Selector}", selector);
        }
        return null;
    }

    private string? ExtractAttribute(HtmlNode? node, string attributeName)
    {
        if (node == null || !node.HasAttributes)
            return null;
            
        var attr = node.Attributes[attributeName];
        return attr?.Value;
    }

    private decimal ExtractPrice(HtmlNode node)
    {
        // Farklı fiyat selector'larını dene (XPath kullan)
        var priceText = ExtractText(node, ".//span[contains(@class, 'price')]")
            ?? ExtractText(node, ".//div[contains(@class, 'price')]")
            ?? ExtractText(node, ".//p[contains(@class, 'price')]")
            ?? ExtractText(node, ".//span[contains(@class, 'product-price')]")
            ?? ExtractText(node, ".//span[contains(@class, 'fiyat')]");

        return ParsePrice(priceText ?? string.Empty);
    }

    private string GenerateCodeFromName(string name)
    {
        // İsimden kod oluştur
        var code = name.ToUpper()
            .Replace(" ", "-")
            .Replace("Ğ", "G")
            .Replace("Ü", "U")
            .Replace("Ş", "S")
            .Replace("İ", "I")
            .Replace("Ö", "O")
            .Replace("Ç", "C");
        
        code = Regex.Replace(code, @"[^A-Z0-9\-]", "");
        
        if (code.Length > 20)
            code = code.Substring(0, 20);
        
        return code + "-" + Guid.NewGuid().ToString().Substring(0, 4).ToUpper();
    }

    public async Task<int> ImportProductsFromLedarabulAsync(string url, int categoryId = 1)
    {
        var scrapedProducts = await ScrapeProductsAsync(url);
        var importedCount = 0;
        var skippedCount = 0;

        // Transaction başlat - tüm ürünler atomik olarak eklensin
        await _unitOfWork.BeginTransactionAsync();

        try
        {
        foreach (var scrapedProduct in scrapedProducts)
        {
            // Failed-iteration cleanup'ta sadece BU iterasyonun entity'lerini detach edebilmek
            // icin local referanslari tutuyoruz — eskiden ClearChangeTracker() cagrisi onceki
            // iterasyonlarin pending update'lerini de discard ediyordu (Product.StockQuantity
            // refresh gibi), bu nedenle bazi urunler StockLevel/StockMovement satirlari yarim
            // kalabiliyordu.
            Product? currentProduct = null;
            StockMovement? currentMovement = null;
            try
            {
                // Ürün kodu kontrolü
                if (await _productRepository.CodeExistsAsync(scrapedProduct.Code))
                {
                    _logger.LogWarning("Ürün zaten mevcut: {Code} - {Name}",
                        scrapedProduct.Code, scrapedProduct.Name);
                    skippedCount++;
                    continue;
                }

                // Kategori kontrolü
                if (!await _categoryRepository.ExistsAsync(categoryId))
                {
                    _logger.LogWarning("Kategori bulunamadı: {CategoryId}", categoryId);
                    categoryId = 1; // Varsayılan kategori
                }

                currentProduct = new Product
                {
                    Code = EstokDemo.Core.Domain.ValueObjects.ProductCode.Create(scrapedProduct.Code),
                    Name = scrapedProduct.Name,
                    Description = scrapedProduct.Description,
                    CategoryId = categoryId,
                    UnitPrice = EstokDemo.Core.Domain.ValueObjects.Money.CreateTurkishLira(scrapedProduct.UnitPrice),
                    StockQuantity = scrapedProduct.StockQuantity, // Scraped product'tan gelen stok miktarını kullan
                    MinStockLevel = scrapedProduct.MinStockLevel,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow
                };

                await _productRepository.AddAsync(currentProduct);
                await _unitOfWork.SaveChangesAsync(); // Product'ı kaydet ki ID alınsın

                _logger.LogInformation("Ürün eklendi: {Code} - {Name}, Stok: {Stock}",
                    currentProduct.Code, currentProduct.Name, scrapedProduct.StockQuantity);

                // Eğer stok miktarı > 0 ise, stok giriş hareketi oluştur ve StockLevel'ı güncelle
                if (scrapedProduct.StockQuantity > 0)
                {
                    // Varsayılan depoyu bul (Ana Depo)
                    var defaultWarehouse = (await _warehouseRepository.GetAllAsync())
                        .FirstOrDefault(w => w.IsActive);

                    if (defaultWarehouse != null)
                    {
                        // User ID'yi HttpContext'ten al, yoksa null bırak
                        var userIdClaim = _httpContextAccessor?.HttpContext?.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                        int? userId = userIdClaim != null && int.TryParse(userIdClaim, out var parsedUserId)
                            ? parsedUserId
                            : null;

                        currentMovement = new StockMovement
                        {
                            ProductId = currentProduct.Id,
                            WarehouseId = defaultWarehouse.Id,
                            MovementType = MovementType.In,
                            Quantity = scrapedProduct.StockQuantity,
                            Notes = $"Ledarabul.com'dan otomatik içe aktarma - Başlangıç stoku",
                            Date = DateTime.UtcNow,
                            UserId = userId,
                            CreatedAt = DateTime.UtcNow
                        };

                        await _stockMovementRepository.AddAsync(currentMovement);

                        // StockLevel'ı güncelle (StockMovementsController'daki mantık)
                        await _stockLevelRepository.UpdateQuantityAsync(
                            currentProduct.Id,
                            defaultWarehouse.Id,
                            scrapedProduct.StockQuantity);

                        // Product.StockQuantity'yi güncelle (tüm depolardaki stokların toplamı)
                        var allStockLevels = await _stockLevelRepository.GetByProductIdAsync(currentProduct.Id);
                        currentProduct.StockQuantity = allStockLevels.Sum(sl => sl.Quantity);
                        await _productRepository.UpdateAsync(currentProduct);

                        _logger.LogInformation("Stok giriş hareketi ve stok seviyesi güncellendi: {Code}, Miktar: {Quantity}",
                            currentProduct.Code, scrapedProduct.StockQuantity);
                    }
                    else
                    {
                        _logger.LogWarning("Varsayılan depo bulunamadı. Stok hareketi oluşturulamadı.");
                    }
                }

                importedCount++;
            }
            catch (Microsoft.EntityFrameworkCore.DbUpdateException dbEx)
                when (dbEx.InnerException?.Message?.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase) == true
                      || dbEx.InnerException?.Message?.Contains("duplicate", StringComparison.OrdinalIgnoreCase) == true)
            {
                // TOCTOU: ayni kodu eszamanli iki import insert etmeye calistiginda DB
                // unique constraint koruyor — hatayi yutup skip say.
                // ClearChangeTracker() yerine sadece BU iterasyonun entity'lerini detach et
                // ki onceki iterasyonlarin pending Product.StockQuantity update'leri kaybolmasin.
                _logger.LogWarning("Eszamanli import — duplicate kod skip edildi: {Code}", scrapedProduct.Code);
                skippedCount++;
                DetachIfTracked(currentMovement);
                DetachIfTracked(currentProduct);
            }
            catch (Exception ex)
            {
                // Iptal isteklerini swallow etme — outer catch transactionu rollback etsin.
                if (ex is OperationCanceledException) throw;

                // ClearChangeTracker() yerine sadece BU iterasyonun entity'lerini detach et:
                // onceki iterasyonlarin pending update'leri (StockQuantity refresh vb.)
                // boylece kayip olmaz; sadece bu basarisiz urunun ekleri tracker'dan dusurulur.
                _logger.LogError(ex, "Ürün eklenirken hata, atlandi: {Code}", scrapedProduct.Code);
                DetachIfTracked(currentMovement);
                DetachIfTracked(currentProduct);
                skippedCount++;
            }
        }

        await _unitOfWork.SaveChangesAsync();

            // Transaction commit
            await _unitOfWork.CommitTransactionAsync();

            _logger.LogInformation("İçe aktarma tamamlandı. Eklenen: {Imported}, Atlanan: {Skipped}",
                importedCount, skippedCount);

            return importedCount;
        }
        catch (Exception ex)
        {
            // Transaction rollback on error
            await _unitOfWork.RollbackTransactionAsync();
            _logger.LogError(ex, "İçe aktarma sırasında kritik hata. Transaction geri alındı.");
            throw;
        }
    }

    /// <summary>
    /// Sadece verilen entity'yi change tracker'dan dusurur — onceki iterasyonlarin pending
    /// update'lerini koruyarak iteration-local cleanup yapar (eski ClearChangeTracker'in
    /// her seyi atip prior iterasyonlarin StockLevel/StockMovement satirlarini yarim
    /// birakmasinin onune gecer).
    /// </summary>
    private void DetachIfTracked(object? entity)
    {
        if (entity == null) return;
        var entry = _dbContext.Entry(entity);
        if (entry.State != EntityState.Detached)
        {
            entry.State = EntityState.Detached;
        }
    }
}

