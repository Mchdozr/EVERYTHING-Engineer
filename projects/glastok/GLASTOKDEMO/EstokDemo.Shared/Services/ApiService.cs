using EstokDemo.Application.DTOs;
using EstokDemo.Core.Interfaces;
using EstokDemo.Shared.DTOs;
using System.Globalization;
using System.Net.Http.Json;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace EstokDemo.Shared.Services;

public class ApiService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<ApiService>? _logger;

    public ApiService(HttpClient httpClient, ILogger<ApiService>? logger = null)
    {
        _httpClient = httpClient;
        _logger = logger;
        
        // BaseAddress validation
        if (_httpClient.BaseAddress == null)
        {
            throw new InvalidOperationException(
                "HttpClient BaseAddress ayarlanmamış. " +
                "appsettings.json'da ApiSettings:BaseUrl kontrol edin. " +
                "Program.cs'de AddHttpClient<ApiService> ile BaseAddress ayarlandığından emin olun.");
        }
    }

    #region Dashboard

    public async Task<DashboardSummaryDto> GetDashboardSummaryAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await _httpClient.GetFromJsonAsync<DashboardSummaryDto>(
                "/api/dashboard/summary",
                cancellationToken)
                ?? new DashboardSummaryDto();
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Dashboard özeti alınırken hata oluştu: {ex.Message}", ex);
        }
    }

    #endregion

    #region Products

    public async Task<PagedResultDto<ProductDto>> GetProductsAsync(int pageNumber = 1, int pageSize = 10, string? searchTerm = null, CancellationToken cancellationToken = default)
    {
        try
        {
            var url = $"/api/products?pageNumber={pageNumber}&pageSize={pageSize}";
            if (!string.IsNullOrEmpty(searchTerm))
            {
                url += $"&searchTerm={Uri.EscapeDataString(searchTerm)}";
            }
            var response = await _httpClient.GetAsync(url, cancellationToken);
            await ApiErrors.EnsureSuccessAsync(response);
            return await response.Content.ReadFromJsonAsync<PagedResultDto<ProductDto>>(cancellationToken: cancellationToken)
                ?? new PagedResultDto<ProductDto>();
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"API'ye erişilemedi: {ex.Message}. BaseUrl: {_httpClient.BaseAddress}", ex);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new Exception($"Ürünler alınırken hata oluştu: {ex.Message}", ex);
        }
    }

    public async Task<ProductDto?> GetProductAsync(int id)
    {
        try
        {
            return await _httpClient.GetFromJsonAsync<ProductDto>($"/api/products/{id}");
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Ürün getirilirken hata: {ex.Message}", ex);
        }
    }

    public async Task<ProductDto?> GetProductByBarcodeAsync(string barcode)
        => await GetProductByBarcodeAsync(barcode, CancellationToken.None);

    public async Task<ProductDto?> GetProductByBarcodeAsync(
        string barcode,
        CancellationToken cancellationToken)
    {
        using var response = await _httpClient.GetAsync(
            $"/api/products/barcode/{Uri.EscapeDataString(barcode)}",
            cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<ProductDto>(
            cancellationToken: cancellationToken);
    }

    /// <summary>İÇE-03: içe aktarmadan önce ön izleme (veritabanına yazmaz).</summary>
    public async Task<ProductFilePreviewDto> PreviewProductFileAsync(
        Stream content,
        string fileName,
        int? headerRow = null,
        IReadOnlyDictionary<string, int>? columns = null,
        CancellationToken cancellationToken = default)
    {
        using var form = ProductFileForm(content, fileName, headerRow, columns);
        using var response = await _httpClient.PostAsync("/api/product-import/preview", form, cancellationToken);
        await ApiErrors.EnsureSuccessAsync(response, cancellationToken);

        return await response.Content.ReadFromJsonAsync<ProductFilePreviewDto>(cancellationToken: cancellationToken)
            ?? new ProductFilePreviewDto();
    }

    private static MultipartFormDataContent ProductFileForm(
        Stream content,
        string fileName,
        int? headerRow,
        IReadOnlyDictionary<string, int>? columns)
    {
        var form = new MultipartFormDataContent();
        var fileContent = new StreamContent(content);
        var mediaType = fileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
            ? "application/pdf"
            : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        form.Add(fileContent, "file", fileName);
        if (headerRow.HasValue)
            form.Add(new StringContent(headerRow.Value.ToString(CultureInfo.InvariantCulture)), "headerRow");
        if (columns is { Count: > 0 })
            form.Add(new StringContent(string.Join(",", columns.Select(pair =>
                $"{pair.Key}:{pair.Value.ToString(CultureInfo.InvariantCulture)}"))), "columns");
        return form;
    }

    public async Task<ProductFileImportResultDto> ImportProductFileAsync(
        Stream content,
        string fileName,
        int categoryId,
        int? headerRow = null,
        IReadOnlyDictionary<string, int>? columns = null,
        CancellationToken cancellationToken = default)
    {
        using var form = ProductFileForm(content, fileName, headerRow, columns);
        form.Add(new StringContent(categoryId.ToString(CultureInfo.InvariantCulture)), "categoryId");

        using var response = await _httpClient.PostAsync("/api/product-import/file", form, cancellationToken);
        await ApiErrors.EnsureSuccessAsync(response, cancellationToken);

        return await response.Content.ReadFromJsonAsync<ProductFileImportResultDto>(cancellationToken: cancellationToken)
            ?? new ProductFileImportResultDto();
    }

    public async Task<ProductDto> CreateProductAsync(CreateProductDto product)
    {
        try
        {
            var response = await _httpClient.PostAsJsonAsync("/api/products", product);
            await ApiErrors.EnsureSuccessAsync(response);
            return await response.Content.ReadFromJsonAsync<ProductDto>() 
                ?? throw new Exception("Ürün oluşturulamadı.");
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Ürün oluşturulurken hata: {ex.Message}", ex);
        }
    }

    public async Task UpdateProductAsync(int id, UpdateProductDto product)
    {
        try
        {
            var response = await _httpClient.PutAsJsonAsync($"/api/products/{id}", product);
            await ApiErrors.EnsureSuccessAsync(response);
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Ürün güncellenirken hata: {ex.Message}", ex);
        }
    }

    public async Task DeleteProductAsync(int id)
    {
        try
        {
            var response = await _httpClient.DeleteAsync($"/api/products/{id}");
            await ApiErrors.EnsureSuccessAsync(response);
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Ürün silinirken hata: {ex.Message}", ex);
        }
    }

    public async Task<List<ProductStockLevelDto>> GetProductStockLevelsAsync(int productId, int? excludeSalesOrderId = null)
    {
        try
        {
            var qs = excludeSalesOrderId.HasValue ? $"?excludeSalesOrderId={excludeSalesOrderId.Value}" : "";
            return await _httpClient.GetFromJsonAsync<List<ProductStockLevelDto>>($"/api/products/{productId}/stock-levels{qs}")
                ?? new List<ProductStockLevelDto>();
        }
        catch (HttpRequestException ex)
        {
            _logger?.LogWarning(ex, "Failed to get stock levels for product: {ProductId}", productId);
            return new List<ProductStockLevelDto>();
        }
    }

    #endregion

    #region Categories

    public async Task<List<CategoryDto>> GetCategoriesAsync()
    {
        try
        {
            var response = await _httpClient.GetAsync("/api/categories");
            await ApiErrors.EnsureSuccessAsync(response);
            return await response.Content.ReadFromJsonAsync<List<CategoryDto>>()
                ?? new List<CategoryDto>();
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Kategoriler alınırken hata: {ex.Message}", ex);
        }
    }

    /// <summary>FON-18: ölçü birimleri (ürün formu).</summary>
    public async Task<List<UnitOfMeasureDto>> GetUnitsAsync(bool includeInactive = false)
    {
        var response = await _httpClient.GetAsync($"/api/units?includeInactive={(includeInactive ? "true" : "false")}");
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<List<UnitOfMeasureDto>>() ?? new List<UnitOfMeasureDto>();
    }

    /// <summary>ÜRN-04: birim ekleme / düzenleme (yönetici).</summary>
    public async Task<UnitOfMeasureDto> SaveUnitAsync(int? id, SaveUnitOfMeasureDto dto)
    {
        var response = id is null
            ? await _httpClient.PostAsJsonAsync("/api/units", dto)
            : await _httpClient.PutAsJsonAsync($"/api/units/{id}", dto);
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<UnitOfMeasureDto>() ?? throw new Exception("Birim kaydedilemedi.");
    }

    /// <summary>ÜRN-04: işletme ayarları (belge numarası, KDV, para birimi, saat dilimi).</summary>
    public async Task<BusinessSettingsDto> GetBusinessSettingsAsync()
    {
        var response = await _httpClient.GetAsync("/api/settings/business");
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<BusinessSettingsDto>() ?? new BusinessSettingsDto();
    }

    public async Task<BusinessSettingsDto> UpdateBusinessSettingsAsync(BusinessSettingsDto dto)
    {
        var response = await _httpClient.PutAsJsonAsync("/api/settings/business", dto);
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<BusinessSettingsDto>() ?? dto;
    }

    public async Task<CategoryDto?> GetCategoryAsync(int id)
    {
        try
        {
            return await _httpClient.GetFromJsonAsync<CategoryDto>($"/api/categories/{id}");
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Kategori getirilirken hata: {ex.Message}", ex);
        }
    }

    public async Task<CategoryDto> CreateCategoryAsync(CreateCategoryDto category)
    {
        try
        {
            var response = await _httpClient.PostAsJsonAsync("/api/categories", category);
            await ApiErrors.EnsureSuccessAsync(response);
            return await response.Content.ReadFromJsonAsync<CategoryDto>()
                ?? throw new Exception("Kategori oluşturulamadı.");
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Kategori oluşturulurken hata: {ex.Message}", ex);
        }
    }

    public async Task UpdateCategoryAsync(int id, UpdateCategoryDto category)
    {
        try
        {
            var response = await _httpClient.PutAsJsonAsync($"/api/categories/{id}", category);
            await ApiErrors.EnsureSuccessAsync(response);
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Kategori güncellenirken hata: {ex.Message}", ex);
        }
    }

    public async Task DeleteCategoryAsync(int id)
    {
        try
        {
            var response = await _httpClient.DeleteAsync($"/api/categories/{id}");
            await ApiErrors.EnsureSuccessAsync(response);
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Kategori silinirken hata: {ex.Message}", ex);
        }
    }

    #endregion

    #region Warehouses

    public async Task<List<WarehouseDto>> GetWarehousesAsync()
    {
        try
        {
            var response = await _httpClient.GetAsync("/api/warehouses");
            await ApiErrors.EnsureSuccessAsync(response);
            return await response.Content.ReadFromJsonAsync<List<WarehouseDto>>() 
                ?? new List<WarehouseDto>();
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Depolar alınırken hata: {ex.Message}", ex);
        }
    }

    public async Task<WarehouseDto?> GetWarehouseAsync(int id)
    {
        try
        {
            return await _httpClient.GetFromJsonAsync<WarehouseDto>($"/api/warehouses/{id}");
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Depo getirilirken hata: {ex.Message}", ex);
        }
    }

    public async Task<WarehouseDto> CreateWarehouseAsync(CreateWarehouseDto warehouse)
    {
        try
        {
            var response = await _httpClient.PostAsJsonAsync("/api/warehouses", warehouse);
            await ApiErrors.EnsureSuccessAsync(response);
            return await response.Content.ReadFromJsonAsync<WarehouseDto>() 
                ?? throw new Exception("Depo oluşturulamadı.");
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Depo oluşturulurken hata: {ex.Message}", ex);
        }
    }

    public async Task UpdateWarehouseAsync(int id, UpdateWarehouseDto warehouse)
    {
        try
        {
            var response = await _httpClient.PutAsJsonAsync($"/api/warehouses/{id}", warehouse);
            await ApiErrors.EnsureSuccessAsync(response);
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Depo güncellenirken hata: {ex.Message}", ex);
        }
    }

    public async Task DeleteWarehouseAsync(int id)
    {
        try
        {
            var response = await _httpClient.DeleteAsync($"/api/warehouses/{id}");
            await ApiErrors.EnsureSuccessAsync(response);
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Depo silinirken hata: {ex.Message}", ex);
        }
    }

    #endregion

    #region Stock Movements

    public async Task<PagedResultDto<StockMovementDto>> GetStockMovementsAsync(
        int pageNumber = 1,
        int pageSize = 50,
        int? productId = null,
        int? warehouseId = null,
        string? movementType = null,
        DateTime? startDate = null,
        DateTime? endDate = null)
    {
        try
        {
            var queryParams = new List<string>
            {
                $"pageNumber={pageNumber}",
                $"pageSize={pageSize}"
            };
            if (productId.HasValue) queryParams.Add($"productId={productId.Value}");
            if (warehouseId.HasValue) queryParams.Add($"warehouseId={warehouseId.Value}");
            if (!string.IsNullOrWhiteSpace(movementType)) queryParams.Add($"movementType={Uri.EscapeDataString(movementType)}");
            if (startDate.HasValue) queryParams.Add($"startDate={Uri.EscapeDataString(startDate.Value.ToString("o"))}");
            if (endDate.HasValue) queryParams.Add($"endDate={Uri.EscapeDataString(endDate.Value.ToString("o"))}");

            var url = "/api/stock-movements?" + string.Join("&", queryParams);

            return await _httpClient.GetFromJsonAsync<PagedResultDto<StockMovementDto>>(url)
                ?? new PagedResultDto<StockMovementDto>
                {
                    Items = new List<StockMovementDto>(),
                    TotalCount = 0,
                    PageNumber = pageNumber,
                    PageSize = pageSize
                };
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Stok hareketleri getirilirken hata: {ex.Message}", ex);
        }
    }

    public async Task<StockMovementDto> CreateStockMovementAsync(CreateStockMovementDto movement)
    {
        var response = await _httpClient.PostAsJsonAsync("/api/stock-movements", movement);

        if (!response.IsSuccessStatusCode)
        {
            throw await ApiErrors.CreateAsync(response, "Stok hareketi oluşturulamadı");
        }

        return await response.Content.ReadFromJsonAsync<StockMovementDto>()
            ?? throw new Exception("Stok hareketi oluşturulamadı.");
    }

    public async Task<StockMovementDto?> GetStockMovementAsync(int id)
    {
        try
        {
            return await _httpClient.GetFromJsonAsync<StockMovementDto>($"/api/stock-movements/{id}");
        }
        catch (HttpRequestException ex)
        {
            _logger?.LogWarning(ex, "Stok hareketi getirilirken hata: {Id}", id);
            return null;
        }
    }

    public async Task UpdateStockMovementAsync(int id, UpdateStockMovementDto movement)
    {
        var response = await _httpClient.PutAsJsonAsync($"/api/stock-movements/{id}", movement);
        if (!response.IsSuccessStatusCode)
        {
            throw await ApiErrors.CreateAsync(response, "Stok hareketi güncellenemedi");
        }
    }

    #endregion

    #region Reports

    public async Task<PagedResultDto<StockReportDto>> GetStockLevelsPageAsync(
        int pageNumber = 1,
        int pageSize = 50,
        int? warehouseId = null,
        string? search = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var url = $"/api/reports/stock-levels?pageNumber={pageNumber}&pageSize={pageSize}";
            if (warehouseId.HasValue) url += $"&warehouseId={warehouseId.Value}";
            if (!string.IsNullOrWhiteSpace(search))
                url += $"&search={Uri.EscapeDataString(search)}";
            return await _httpClient.GetFromJsonAsync<PagedResultDto<StockReportDto>>(
                url, cancellationToken) ?? new PagedResultDto<StockReportDto>();
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Stok seviyeleri getirilirken hata: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Compatibility shim for legacy callers that require the complete stock-level list.
    /// New UI code must use <see cref="GetStockLevelsPageAsync"/> to keep memory bounded.
    /// </summary>
    [Obsolete("Compatibility shim only. Use GetStockLevelsPageAsync for server-side paging.")]
    public Task<List<StockReportDto>> GetStockLevelsAsync() =>
        GetAllStockLevelsCompatibilityAsync(CancellationToken.None);

    /// <summary>
    /// Cancellation-aware compatibility shim for complete-list callers.
    /// New UI code must use <see cref="GetStockLevelsPageAsync"/>.
    /// </summary>
    [Obsolete("Compatibility shim only. Use GetStockLevelsPageAsync for server-side paging.")]
    public Task<List<StockReportDto>> GetStockLevelsAsync(
        CancellationToken cancellationToken) =>
        GetAllStockLevelsCompatibilityAsync(cancellationToken);

    private async Task<List<StockReportDto>> GetAllStockLevelsCompatibilityAsync(
        CancellationToken cancellationToken)
    {
        const int pageSize = 200;
        var allItems = new List<StockReportDto>();
        var pageNumber = 1;
        var totalCount = int.MaxValue;

        while (allItems.Count < totalCount)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var page = await GetStockLevelsPageAsync(
                pageNumber,
                pageSize,
                cancellationToken: cancellationToken);
            totalCount = page.TotalCount;
            if (page.Items.Count == 0)
                break;

            allItems.AddRange(page.Items);
            pageNumber++;
        }

        return allItems;
    }

    public async Task<List<LowStockReportDto>> GetLowStockAsync()
    {
        try
        {
            var response = await _httpClient.GetAsync("/api/reports/low-stock");
            await ApiErrors.EnsureSuccessAsync(response);
            var paged = await response.Content.ReadFromJsonAsync<PagedResultDto<LowStockReportDto>>();
            return paged?.Items ?? new List<LowStockReportDto>();
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Düşük stok raporu alınırken hata: {ex.Message}", ex);
        }
    }

    public async Task<PagedResultDto<LowStockReportDto>> GetLowStockPageAsync(
        int pageNumber = 1,
        int pageSize = 50,
        int? warehouseId = null,
        string? search = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var url = $"/api/reports/low-stock?pageNumber={pageNumber}&pageSize={pageSize}";
            if (warehouseId.HasValue) url += $"&warehouseId={warehouseId.Value}";
            if (!string.IsNullOrWhiteSpace(search))
                url += $"&search={Uri.EscapeDataString(search)}";
            var response = await _httpClient.GetAsync(url, cancellationToken);
            await ApiErrors.EnsureSuccessAsync(response);
            return await response.Content.ReadFromJsonAsync<PagedResultDto<LowStockReportDto>>(
                cancellationToken: cancellationToken)
                ?? new PagedResultDto<LowStockReportDto>();
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Düşük stok raporu alınırken hata: {ex.Message}", ex);
        }
    }

    public Task<PagedResultDto<LowStockReportDto>> GetLowStockPagedAsync(int pageSize = 200) =>
        GetLowStockPageAsync(pageSize: pageSize);

    public Task<PagedResultDto<StockReportDto>> GetStockLevelsPagedAsync(int pageSize = 200) =>
        GetStockLevelsPageAsync(pageSize: pageSize);

    #endregion

    #region Advanced Reports

    public async Task<List<SalesTrendReportDto>> GetSalesTrendsAsync(
        DateTime? startDate = null,
        DateTime? endDate = null,
        int days = 30,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var url = $"/api/reports/sales-trends?days={days}";
            if (startDate.HasValue) url += $"&startDate={startDate.Value:yyyy-MM-dd}";
            if (endDate.HasValue) url += $"&endDate={endDate.Value:yyyy-MM-dd}";

            var response = await _httpClient.GetAsync(url, cancellationToken);
            await ApiErrors.EnsureSuccessAsync(response);

            return await response.Content.ReadFromJsonAsync<List<SalesTrendReportDto>>(
                cancellationToken: cancellationToken) ?? new List<SalesTrendReportDto>();
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Satış trendleri getirilirken hata: {ex.Message}", ex);
        }
    }

    public async Task<List<TopSellingProductDto>> GetTopSellingProductsAsync(
        int top = 10,
        DateTime? startDate = null,
        DateTime? endDate = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var url = $"/api/reports/top-selling?top={top}";
            if (startDate.HasValue) url += $"&startDate={startDate.Value:yyyy-MM-dd}";
            if (endDate.HasValue) url += $"&endDate={endDate.Value:yyyy-MM-dd}";
            
            var response = await _httpClient.GetAsync(url, cancellationToken);
            await ApiErrors.EnsureSuccessAsync(response);
            
            return await response.Content.ReadFromJsonAsync<List<TopSellingProductDto>>(
                cancellationToken: cancellationToken)
                ?? new List<TopSellingProductDto>();
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"API'ye erişilemedi: {ex.Message}", ex);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new Exception($"Veri alınırken hata oluştu: {ex.Message}", ex);
        }
    }

    public async Task<PagedResultDto<ProfitabilityReportDto>> GetProfitabilityPageAsync(
        int pageNumber = 1,
        int pageSize = 50,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var response = await _httpClient.GetAsync(
                $"/api/reports/profitability?pageNumber={pageNumber}&pageSize={pageSize}",
                cancellationToken);
            await ApiErrors.EnsureSuccessAsync(response);

            return await response.Content.ReadFromJsonAsync<PagedResultDto<ProfitabilityReportDto>>(
                cancellationToken: cancellationToken) ?? new PagedResultDto<ProfitabilityReportDto>();
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"API'ye erişilemedi: {ex.Message}", ex);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new Exception($"Veri alınırken hata oluştu: {ex.Message}", ex);
        }
    }

    public async Task<List<ProfitabilityReportDto>> GetProfitabilityReportAsync()
    {
        var page = await GetProfitabilityPageAsync();
        return page.Items;
    }

    public async Task<PagedResultDto<StockAgingReportDto>> GetStockAgingPageAsync(
        int pageNumber = 1,
        int pageSize = 50,
        int? warehouseId = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var url = $"/api/reports/stock-aging?pageNumber={pageNumber}&pageSize={pageSize}";
            if (warehouseId.HasValue) url += $"&warehouseId={warehouseId.Value}";
            var response = await _httpClient.GetAsync(url, cancellationToken);
            await ApiErrors.EnsureSuccessAsync(response);

            return await response.Content.ReadFromJsonAsync<PagedResultDto<StockAgingReportDto>>(
                cancellationToken: cancellationToken) ?? new PagedResultDto<StockAgingReportDto>();
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"API'ye erişilemedi: {ex.Message}", ex);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new Exception($"Veri alınırken hata oluştu: {ex.Message}", ex);
        }
    }

    public async Task<List<StockAgingReportDto>> GetStockAgingReportAsync()
    {
        var page = await GetStockAgingPageAsync();
        return page.Items;
    }

    #endregion

    #region Scraper

    /// <summary>
    /// Preview products from a URL before importing (Admin only)
    /// </summary>
    public async Task<ScraperPreviewResponse> PreviewScraperAsync(string url)
    {
        try
        {
            var response = await _httpClient.GetAsync($"/api/scraper/ledarabul/preview?url={Uri.EscapeDataString(url)}");

            if (response.IsSuccessStatusCode)
            {
                return await response.Content.ReadFromJsonAsync<ScraperPreviewResponse>()
                    ?? new ScraperPreviewResponse { Success = false, Message = "Yanit alinamadi." };
            }

            var errorContent = await response.Content.ReadAsStringAsync();
            return new ScraperPreviewResponse
            {
                Success = false,
                Message = $"Hata: {(int)response.StatusCode}. {errorContent}"
            };
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Scraper preview hatasi: {Url}", url);
            return new ScraperPreviewResponse
            {
                Success = false,
                Message = $"Baglanti hatasi: {ex.Message}"
            };
        }
    }

    /// <summary>
    /// Import products from a URL (Admin only)
    /// </summary>
    public async Task<ScraperImportResponse> ImportScraperAsync(string url, int categoryId)
    {
        try
        {
            var request = new ScraperImportRequest { Url = url, CategoryId = categoryId };
            var response = await _httpClient.PostAsJsonAsync("/api/scraper/ledarabul/import", request);

            if (response.IsSuccessStatusCode)
            {
                return await response.Content.ReadFromJsonAsync<ScraperImportResponse>()
                    ?? new ScraperImportResponse { Success = false, Message = "Yanit alinamadi." };
            }

            var errorContent = await response.Content.ReadAsStringAsync();
            return new ScraperImportResponse
            {
                Success = false,
                Message = $"Hata: {(int)response.StatusCode}. {errorContent}"
            };
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Scraper import hatasi: {Url}", url);
            return new ScraperImportResponse
            {
                Success = false,
                Message = $"Baglanti hatasi: {ex.Message}"
            };
        }
    }

    #endregion

    #region Authentication

    /// <summary>
    /// Attempt to login with the provided credentials
    /// </summary>
    public async Task<LoginResponse?> LoginAsync(string username, string password)
    {
        var response = await _httpClient.PostAsJsonAsync("/api/auth/login",
            new { Username = username, Password = password });

        if (response.IsSuccessStatusCode)
        {
            return await response.Content.ReadFromJsonAsync<LoginResponse>();
        }

        var errorContent = await response.Content.ReadAsStringAsync();
        throw new HttpRequestException($"Status: {(int)response.StatusCode}. {errorContent}");
    }

    // GÜV-13: yenileme ve çıkış sunucu tarafı oturumda (EstokDemo.Blazor/Services/Bff/BffAuthApiClient);
    // token'lar bu istemciye ve tarayıcıya verilmez, AuthorizationMessageHandler oturumdan ekler.

    #endregion

    #region User Management

    public async Task<List<UserListDto>> GetUsersAsync()
    {
        try
        {
            return await _httpClient.GetFromJsonAsync<List<UserListDto>>("/api/users")
                ?? new List<UserListDto>();
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Kullanicilar getirilirken hata: {ex.Message}", ex);
        }
    }

    public async Task<UserDetailDto?> GetUserAsync(int id)
    {
        try
        {
            return await _httpClient.GetFromJsonAsync<UserDetailDto>($"/api/users/{id}");
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Kullanici getirilirken hata: {ex.Message}", ex);
        }
    }

    public async Task<UserDetailDto> CreateUserAsync(CreateUserRequest request)
    {
        var response = await _httpClient.PostAsJsonAsync("/api/users", request);
        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadAsStringAsync();
            var detail = ApiErrorReader.ReadMessage(error);
            throw new Exception(string.IsNullOrWhiteSpace(detail)
                ? $"Kullanıcı oluşturulamadı (HTTP {(int)response.StatusCode})."
                : detail);
        }
        return await response.Content.ReadFromJsonAsync<UserDetailDto>()
            ?? throw new Exception("Kullanıcı oluşturulamadı.");
    }

    public async Task UpdateUserAsync(int id, UpdateUserRequest request)
    {
        var response = await _httpClient.PutAsJsonAsync($"/api/users/{id}", request);
        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadAsStringAsync();
            var detail = ApiErrorReader.ReadMessage(error);
            throw new Exception(string.IsNullOrWhiteSpace(detail)
                ? $"Kullanıcı güncellenemedi (HTTP {(int)response.StatusCode})."
                : detail);
        }
    }

    public async Task ChangeUserPasswordAsync(int id, ChangePasswordRequest request)
    {
        var response = await _httpClient.PutAsJsonAsync($"/api/users/{id}/password", request);
        if (!response.IsSuccessStatusCode)
        {
            throw await ApiErrors.CreateAsync(response, "Şifre değiştirilemedi");
        }
    }

    public async Task UpdateUserPermissionsAsync(int id, UserPermissionsDto permissions)
    {
        var response = await _httpClient.PutAsJsonAsync($"/api/users/{id}/permissions", permissions);
        if (!response.IsSuccessStatusCode)
        {
            throw await ApiErrors.CreateAsync(response, "İzinler güncellenemedi");
        }
    }

    public async Task DeleteUserAsync(int id)
    {
        var response = await _httpClient.DeleteAsync($"/api/users/{id}");
        if (!response.IsSuccessStatusCode)
        {
            throw await ApiErrors.CreateAsync(response, "Kullanıcı silinemedi");
        }
    }

    public async Task<PagedActivityLogResponse> GetActivityLogAsync(
        string? username = null, string? actionType = null, string? entityType = null,
        DateTime? fromDate = null, DateTime? toDate = null,
        int pageNumber = 1, int pageSize = 50)
    {
        try
        {
            var queryParams = new List<string> { $"pageNumber={pageNumber}", $"pageSize={pageSize}" };
            if (!string.IsNullOrEmpty(username)) queryParams.Add($"username={Uri.EscapeDataString(username)}");
            if (!string.IsNullOrEmpty(actionType)) queryParams.Add($"actionType={Uri.EscapeDataString(actionType)}");
            if (!string.IsNullOrEmpty(entityType)) queryParams.Add($"entityType={Uri.EscapeDataString(entityType)}");
            if (fromDate.HasValue) queryParams.Add($"fromDate={fromDate.Value:yyyy-MM-dd}");
            if (toDate.HasValue) queryParams.Add($"toDate={toDate.Value:yyyy-MM-dd}");

            var url = $"/api/users/activity-log?{string.Join("&", queryParams)}";
            return await _httpClient.GetFromJsonAsync<PagedActivityLogResponse>(url)
                ?? new PagedActivityLogResponse();
        }
        catch (HttpRequestException ex)
        {
            throw new Exception($"Aktivite loglari getirilirken hata: {ex.Message}", ex);
        }
    }

    #endregion

    #region Search

    /// <summary>
    /// Global search across products, categories, and warehouses
    /// </summary>
    public async Task<GlobalSearchResponseDto> SearchAsync(string query, int limit = 5)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(query) || query.Length < 2)
            {
                return new GlobalSearchResponseDto();
            }

            var url = $"/api/search?q={Uri.EscapeDataString(query)}&limit={limit}";
            return await _httpClient.GetFromJsonAsync<GlobalSearchResponseDto>(url)
                ?? new GlobalSearchResponseDto();
        }
        catch (HttpRequestException ex)
        {
            _logger?.LogWarning(ex, "Search failed for query: {Query}", query);
            return new GlobalSearchResponseDto();
        }
    }

    #endregion

    #region Notifications

    /// <summary>
    /// Get notifications for the current user
    /// </summary>
    public async Task<List<NotificationDto>> GetNotificationsAsync(int take = 20, bool includeRead = false)
    {
        try
        {
            var list = await _httpClient.GetFromJsonAsync<List<NotificationDto>>(
                $"/api/notifications?take={take}&includeRead={includeRead}")
                ?? new List<NotificationDto>();
            return list.Where(static n => n is not null).ToList();
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            _logger?.LogDebug(ex, "Notifications skipped (unauthorized).");
            return new List<NotificationDto>();
        }
        catch (HttpRequestException ex)
        {
            _logger?.LogWarning(ex, "Failed to get notifications");
            return new List<NotificationDto>();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger?.LogWarning(ex, "Failed to get notifications");
            return new List<NotificationDto>();
        }
    }

    /// <summary>
    /// Get unread notification count
    /// </summary>
    public async Task<NotificationCountDto> GetNotificationCountAsync()
    {
        try
        {
            return await _httpClient.GetFromJsonAsync<NotificationCountDto>("/api/notifications/count")
                ?? new NotificationCountDto();
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            _logger?.LogDebug(ex, "Notification count skipped (unauthorized).");
            return new NotificationCountDto();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger?.LogDebug(ex, "Notification count unavailable");
            return new NotificationCountDto();
        }
    }

    /// <summary>
    /// Mark a notification as read
    /// </summary>
    public async Task MarkNotificationAsReadAsync(int id)
    {
        try
        {
            await _httpClient.PutAsync($"/api/notifications/{id}/read", null);
        }
        catch (HttpRequestException ex)
        {
            _logger?.LogWarning(ex, "Failed to mark notification as read: {Id}", id);
        }
    }

    /// <summary>
    /// Mark all notifications as read
    /// </summary>
    public async Task MarkAllNotificationsAsReadAsync()
    {
        try
        {
            await _httpClient.PutAsync("/api/notifications/mark-all-read", null);
        }
        catch (HttpRequestException ex)
        {
            _logger?.LogWarning(ex, "Failed to mark all notifications as read");
        }
    }

    #endregion

    #region Customers

    public async Task<List<ProductDto>> SearchProductsAsync(
        string term,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var boundedTerm = (term ?? string.Empty).Trim();
        if (boundedTerm.Length > 100)
            boundedTerm = boundedTerm[..100];
        var boundedPageSize = Math.Clamp(pageSize, 1, 50);
        return await _httpClient.GetFromJsonAsync<List<ProductDto>>(
            $"/api/products/search?searchTerm={Uri.EscapeDataString(boundedTerm)}&pageSize={boundedPageSize}",
            cancellationToken) ?? [];
    }

    public async Task<PagedResultDto<CustomerDto>> GetCustomersAsync(int pageNumber = 1, int pageSize = 20, string? search = null)
    {
        var url = $"/api/customers?pageNumber={pageNumber}&pageSize={pageSize}";
        if (!string.IsNullOrEmpty(search)) url += $"&search={Uri.EscapeDataString(search)}";
        var response = await _httpClient.GetAsync(url);
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<PagedResultDto<CustomerDto>>() ?? new();
    }

    public async Task<CustomerDto?> GetCustomerByIdAsync(int id)
    {
        var response = await _httpClient.GetAsync($"/api/customers/{id}");
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<CustomerDto>();
    }

    public async Task<List<CustomerDto>> SearchCustomersAsync(
        string term,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var boundedTerm = (term ?? string.Empty).Trim();
        if (boundedTerm.Length > 100)
            boundedTerm = boundedTerm[..100];
        var boundedPageSize = Math.Clamp(pageSize, 1, 50);
        return await _httpClient.GetFromJsonAsync<List<CustomerDto>>(
            $"/api/customers/search?term={Uri.EscapeDataString(boundedTerm)}&pageSize={boundedPageSize}",
            cancellationToken) ?? [];
    }

    public async Task<List<CustomerDto>> GetActiveCustomersAsync()
    {
        var response = await _httpClient.GetAsync("/api/customers/active");
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<List<CustomerDto>>() ?? new();
    }

    public async Task<CustomerDto?> CreateCustomerAsync(CreateCustomerDto dto)
    {
        var response = await _httpClient.PostAsJsonAsync("/api/customers", dto);
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<CustomerDto>();
    }

    public async Task UpdateCustomerAsync(int id, UpdateCustomerDto dto)
    {
        var response = await _httpClient.PutAsJsonAsync($"/api/customers/{id}", dto);
        await ApiErrors.EnsureSuccessAsync(response);
    }

    public async Task DeleteCustomerAsync(int id)
    {
        var response = await _httpClient.DeleteAsync($"/api/customers/{id}");
        await ApiErrors.EnsureSuccessAsync(response);
    }

    /// <summary>GÜV-17: müşterinin kişisel verilerini geri döndürülemez biçimde siler (anonimleştirme).</summary>
    public async Task AnonymizeCustomerAsync(int id)
    {
        var response = await _httpClient.PostAsync($"/api/customers/{id}/anonymize", content: null);
        await ApiErrors.EnsureSuccessAsync(response);
    }

    #endregion

    #region SalesOrders

    public async Task<PagedResultDto<SalesOrderDto>> GetSalesOrdersAsync(int pageNumber = 1, int pageSize = 20, int? status = null, int? customerId = null)
    {
        var url = $"/api/salesorders?pageNumber={pageNumber}&pageSize={pageSize}";
        if (status.HasValue) url += $"&status={status}";
        if (customerId.HasValue) url += $"&customerId={customerId}";
        var response = await _httpClient.GetAsync(url);
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<PagedResultDto<SalesOrderDto>>() ?? new();
    }

    public async Task<SalesOrderDto?> GetSalesOrderByIdAsync(int id)
    {
        var response = await _httpClient.GetAsync($"/api/salesorders/{id}");
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<SalesOrderDto>();
    }

    public async Task<SalesOrderDto?> CreateSalesOrderAsync(CreateSalesOrderDto dto)
    {
        var response = await _httpClient.PostAsJsonAsync("/api/salesorders", dto);
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<SalesOrderDto>();
    }

    public async Task ConfirmSalesOrderAsync(int id)
    {
        var response = await _httpClient.PutAsJsonAsync($"/api/salesorders/{id}/confirm", new { });
        await EnsureSuccessWithDetailAsync(response);
    }

    public async Task CancelSalesOrderAsync(int id)
    {
        var response = await _httpClient.PutAsJsonAsync($"/api/salesorders/{id}/cancel", new { });
        await EnsureSuccessWithDetailAsync(response);
    }

    public async Task UpdateFulfillmentStatusAsync(int id, int status)
    {
        var response = await _httpClient.PutAsJsonAsync($"/api/salesorders/{id}/fulfillment-status", new { Status = status });
        await EnsureSuccessWithDetailAsync(response);
    }

    #endregion

    #region Invoices

    public async Task<PagedResultDto<InvoiceDto>> GetInvoicesAsync(int pageNumber = 1, int pageSize = 20, int? status = null, int? customerId = null)
    {
        var url = $"/api/invoices?pageNumber={pageNumber}&pageSize={pageSize}";
        if (status.HasValue) url += $"&status={status}";
        if (customerId.HasValue) url += $"&customerId={customerId}";
        var response = await _httpClient.GetAsync(url);
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<PagedResultDto<InvoiceDto>>() ?? new();
    }

    public async Task<InvoiceDto?> GetInvoiceByIdAsync(int id)
    {
        var response = await _httpClient.GetAsync($"/api/invoices/{id}");
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<InvoiceDto>();
    }

    public async Task<byte[]?> GetInvoicePdfAsync(int id)
    {
        const long MaxPdfBytes = 25L * 1024 * 1024;
        try
        {
            var response = await _httpClient.GetAsync($"/api/invoices/{id}/pdf");
            await ApiErrors.EnsureSuccessAsync(response);

            if (response.Content.Headers.ContentLength is long len && len > MaxPdfBytes)
            {
                _logger?.LogWarning("Invoice PDF response too large: {Len} bytes for id {Id}", len, id);
                return null;
            }
            var mediaType = response.Content.Headers.ContentType?.MediaType;
            if (!string.Equals(mediaType, "application/pdf", StringComparison.OrdinalIgnoreCase))
            {
                _logger?.LogWarning("Invoice PDF response has unexpected content type: {Type} for id {Id}", mediaType, id);
                return null;
            }
            return await response.Content.ReadAsByteArrayAsync();
        }
        catch (HttpRequestException ex)
        {
            _logger?.LogWarning(ex, "Failed to get invoice PDF: {Id}", id);
            return null;
        }
    }

    public async Task<InvoiceDto?> CreateInvoiceAsync(CreateInvoiceDto dto)
    {
        var response = await _httpClient.PostAsJsonAsync("/api/invoices", dto);
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<InvoiceDto>();
    }

    /// <summary>
    /// Hızlı Satış: faturayı oluşturup aynı transaction'da keser (UI-02). Aynı sepet için tekrar
    /// denemelerde aynı <paramref name="idempotencyKey"/> gönderilirse ikinci satış oluşmaz (FON-06).
    /// </summary>
    public async Task<InvoiceDto?> QuickSaleCheckoutAsync(CreateInvoiceDto dto, string? idempotencyKey = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/invoices/quick-sale")
        {
            Content = JsonContent.Create(dto)
        };
        if (!string.IsNullOrEmpty(idempotencyKey))
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        var response = await _httpClient.SendAsync(request);
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<InvoiceDto>();
    }

    public async Task<InvoiceDto?> CreateInvoiceFromOrderAsync(CreateInvoiceFromOrderDto dto)
    {
        var response = await _httpClient.PostAsJsonAsync("/api/invoices/from-order", dto);
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<InvoiceDto>();
    }

    public async Task IssueInvoiceAsync(int id)
    {
        var response = await _httpClient.PutAsJsonAsync($"/api/invoices/{id}/issue", new { });
        await ApiErrors.EnsureSuccessAsync(response);
    }

    public async Task CancelInvoiceAsync(int id)
    {
        var response = await _httpClient.PutAsJsonAsync($"/api/invoices/{id}/cancel", new { });
        await ApiErrors.EnsureSuccessAsync(response);
    }

    public async Task DeleteInvoiceAsync(int id)
    {
        var response = await _httpClient.DeleteAsync($"/api/invoices/{id}");
        await ApiErrors.EnsureSuccessAsync(response);
    }

    #endregion

    #region E-Invoice

    public async Task<SendEInvoiceResponse?> SendEInvoiceAsync(int invoiceId)
    {
        var response = await _httpClient.PostAsync($"/api/einvoice/{invoiceId}/send", null);
        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadAsStringAsync();
            return new SendEInvoiceResponse { Errors = new List<string> { error } };
        }
        return await response.Content.ReadFromJsonAsync<SendEInvoiceResponse>();
    }

    public async Task<EInvoiceStatusDto?> GetEInvoiceStatusAsync(int invoiceId)
    {
        var response = await _httpClient.GetAsync($"/api/einvoice/{invoiceId}/status");
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<EInvoiceStatusDto>();
    }

    public async Task<EInvoiceDashboardDto?> GetEInvoiceDashboardAsync()
    {
        var response = await _httpClient.GetAsync("/api/einvoice/dashboard");
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<EInvoiceDashboardDto>();
    }

    public async Task<PagedResultDto<EInvoiceOutboxDto>> GetEInvoiceListAsync(int pageNumber = 1, int pageSize = 20, int? status = null)
    {
        var url = $"/api/einvoice/list?pageNumber={pageNumber}&pageSize={pageSize}";
        if (status.HasValue) url += $"&status={status}";
        var response = await _httpClient.GetAsync(url);
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<PagedResultDto<EInvoiceOutboxDto>>()
            ?? new PagedResultDto<EInvoiceOutboxDto>();
    }

    /// <summary>ÜRN-05: kurulum sihirbazı adım durumları (yalnızca yönetici).</summary>
    public async Task<SetupStatusDto?> GetSetupStatusAsync(CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.GetAsync("/api/setup/status", cancellationToken);
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<SetupStatusDto>(cancellationToken: cancellationToken);
    }

    public async Task<CompanyProfileSummaryDto?> GetCompanyProfileSummaryAsync()
    {
        var response = await _httpClient.GetAsync("/api/companyprofile/summary");
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<CompanyProfileSummaryDto>();
    }

    public async Task<CompanyProfileDto?> GetCompanyProfileAsync()
    {
        var response = await _httpClient.GetAsync("/api/companyprofile");
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<CompanyProfileDto>();
    }

    public async Task<CompanyProfileDto?> UpdateCompanyProfileAsync(UpdateCompanyProfileRequest request)
    {
        var response = await _httpClient.PutAsJsonAsync("/api/companyprofile", request);
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<CompanyProfileDto>();
    }

    public async Task<ConnectionTestResult?> TestCompanyProfileConnectionAsync()
    {
        var response = await _httpClient.PostAsync("/api/companyprofile/test-connection", null);
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<ConnectionTestResult>();
    }

    public async Task<CustomerEInvoiceCheckDto?> CheckCustomerEInvoiceAsync(int customerId)
    {
        var response = await _httpClient.PostAsync($"/api/einvoice/customers/{customerId}/check-einvoice", null);
        await ApiErrors.EnsureSuccessAsync(response);
        return await response.Content.ReadFromJsonAsync<CustomerEInvoiceCheckDto>();
    }

    #endregion

    #region Telegram

    public async Task<TelegramSettingsResponse?> GetTelegramSettingsAsync()
    {
        var response = await _httpClient.GetAsync("/api/telegram/settings");
        await EnsureSuccessWithDetailAsync(response);
        return await response.Content.ReadFromJsonAsync<TelegramSettingsResponse>();
    }

    public async Task UpdateTelegramSettingsAsync(string? chatId, bool isEnabled)
    {
        var response = await _httpClient.PostAsJsonAsync("/api/telegram/settings", new { TelegramChatId = chatId, IsEnabled = isEnabled });
        await EnsureSuccessWithDetailAsync(response);
    }

    public async Task SendTelegramTestAsync()
    {
        // Test mesajı sunucuda yalnızca kayıtlı chat ID'ye gönderilir (Audit S3);
        // istemci artık gövdeyle chat ID iletmiyor. Yeni ID önce kaydedilmeli.
        var response = await _httpClient.PostAsync("/api/telegram/test", content: null);
        await EnsureSuccessWithDetailAsync(response);
    }

    #endregion

    /// <summary>
    /// EnsureSuccessStatusCode yanıt gövdesini okumaz; API BadRequest(ex.Message) ile dönen Türkçe metni iletir.
    /// </summary>
    private static async Task EnsureSuccessWithDetailAsync(HttpResponseMessage response, CancellationToken cancellationToken = default)
    {
        if (response.IsSuccessStatusCode) return;
        var raw = await response.Content.ReadAsStringAsync(cancellationToken);
        throw new InvalidOperationException(ParseHttpErrorDetail(response, raw));
    }

    private static string ParseHttpErrorDetail(HttpResponseMessage response, string raw)
    {
        var fallback = $"HTTP {(int)response.StatusCode} ({response.ReasonPhrase})";
        if (string.IsNullOrWhiteSpace(raw))
            return fallback;

        var trimmed = raw.Trim();

        // BadRequest("mesaj") genelde JSON string: "mesaj"
        if (trimmed.Length >= 2 && trimmed.StartsWith('"') && trimmed.EndsWith('"'))
        {
            try
            {
                var s = JsonSerializer.Deserialize<string>(trimmed);
                if (!string.IsNullOrEmpty(s))
                    return s;
            }
            catch { /* düz metin veya ProblemDetails */ }
        }

        try
        {
            using var doc = JsonDocument.Parse(trimmed);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
                    return error.GetString() ?? trimmed;
                if (root.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String)
                    return detail.GetString() ?? trimmed;
                if (root.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String)
                    return title.GetString() ?? trimmed;
            }
        }
        catch
        {
            return trimmed;
        }

        return trimmed;
    }
}

public class TelegramSettingsResponse
{
    public string? TelegramChatId { get; set; }
    public bool IsEnabled { get; set; }
    public string BotUsername { get; set; } = string.Empty;
    public bool BotConfigured { get; set; }
    public bool BotReady { get; set; }
}
