using AutoMapper;
using EstokDemo.Application.DTOs;
using EstokDemo.Core.Domain.Specifications;
using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Exceptions;
using EstokDemo.Core.Interfaces;

namespace EstokDemo.Application.Services;

/// <summary>
/// Application service implementation for product operations.
/// </summary>
public class ProductService : IProductService
{
    private readonly IProductRepository _productRepository;
    private readonly ICategoryRepository _categoryRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;
    private readonly INotificationService _notificationService;

    private readonly IUnitOfMeasureRepository _unitRepository;

    public ProductService(
        IProductRepository productRepository,
        ICategoryRepository categoryRepository,
        IUnitOfWork unitOfWork,
        IMapper mapper,
        INotificationService notificationService,
        IUnitOfMeasureRepository unitRepository)
    {
        _productRepository = productRepository;
        _categoryRepository = categoryRepository;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
        _notificationService = notificationService;
        _unitRepository = unitRepository;
    }

    /// <inheritdoc/>
    public async Task<PagedResultDto<ProductDto>> GetProductsAsync(int pageNumber, int pageSize, string? searchTerm)
    {
        (pageNumber, pageSize) = Common.PaginationGuards.Clamp(pageNumber, pageSize);

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var (products, totalCount) = await _productRepository.FindActiveProductsBySearchPagedAsync(
                searchTerm,
                pageNumber,
                pageSize);

            var productDtos = _mapper.Map<List<ProductDto>>(products);

            return new PagedResultDto<ProductDto>
            {
                Items = productDtos,
                TotalCount = totalCount,
                PageNumber = pageNumber,
                PageSize = pageSize
            };
        }

        ISpecification<Product> specification = new ProductsWithPagingSpecification(pageNumber, pageSize);
        ISpecification<Product> countSpecification = new ProductsWithCategorySpecification();

        var productsAll = await _productRepository.FindAsync(specification);
        var totalCountAll = await _productRepository.CountAsync(countSpecification);

        var productDtosAll = _mapper.Map<List<ProductDto>>(productsAll);

        return new PagedResultDto<ProductDto>
        {
            Items = productDtosAll,
            TotalCount = totalCountAll,
            PageNumber = pageNumber,
            PageSize = pageSize
        };
    }

    /// <inheritdoc/>
    public async Task<ProductDto?> GetProductByIdAsync(int id)
    {
        var product = await _productRepository.GetByIdAsync(id);
        return product != null ? _mapper.Map<ProductDto>(product) : null;
    }

    /// <inheritdoc/>
    public async Task<IEnumerable<ProductDto>> SearchProductsAsync(string searchTerm)
        => await SearchProductsAsync(searchTerm, 20, CancellationToken.None);

    public async Task<IEnumerable<ProductDto>> SearchProductsAsync(
        string searchTerm,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var products = await _productRepository.SearchAsync(
            searchTerm,
            Math.Clamp(pageSize, 1, 50),
            cancellationToken);
        return _mapper.Map<IEnumerable<ProductDto>>(products);
    }

    /// <inheritdoc/>
    public async Task<ProductDto?> GetProductByBarcodeAsync(string barcode)
    {
        var product = await _productRepository.GetByBarcodeAsync(barcode);
        return product != null ? _mapper.Map<ProductDto>(product) : null;
    }

    /// <inheritdoc/>
    public async Task<ProductDto> CreateProductAsync(CreateProductDto dto)
    {
        if (await _productRepository.CodeExistsAsync(dto.Code))
        {
            // Batch 6 fix#8 — çakışma aktif bir üründe mi yoksa pasif (silinmiş) bir üründe mi?
            // Kod global olarak benzersiz (DB index global), ama kullanıcıya NET sebep gösterilir.
            var activeConflict = await _productRepository.CodeExistsActiveAsync(dto.Code);
            throw new ValidationException(activeConflict
                ? "Ürün kodu zaten kullanılıyor."
                : "Bu ürün kodu, silinmiş (pasif) bir üründe kullanılıyor. Farklı bir kod seçin.");
        }

        if (!await _categoryRepository.ExistsAsync(dto.CategoryId))
        {
            throw new NotFoundException("Kategori", dto.CategoryId);
        }

        var productCode = ProductCode.Create(dto.Code);
        var barcode = !string.IsNullOrWhiteSpace(dto.Barcode)
            ? Barcode.Create(dto.Barcode)
            : null;
        await EnsureBarcodeAvailableAsync(barcode);
        var unitPrice = Money.CreateTurkishLira(dto.UnitPrice);

        var product = new Product
        {
            Code = productCode,
            Name = dto.Name,
            Description = dto.Description,
            Barcode = barcode,
            CategoryId = dto.CategoryId,
            UnitPrice = unitPrice,
            StockQuantity = 0,
            MinStockLevel = dto.MinStockLevel,
            UnitId = (await GetActiveUnitAsync(dto.UnitId ?? UnitOfMeasure.DefaultId)).Id,
            IsActive = true
        };

        await _productRepository.AddAsync(product);
        await _unitOfWork.SaveChangesAsync();

        // MinStockLevel==0 => eşik yok (StockThreshold); IsStockCritical() bunu hariç tutar.
        if (product.IsStockCritical())
        {
            await _notificationService.CreateLowStockAlertAsync(
                product.Id,
                product.Name,
                product.StockQuantity,
                product.MinStockLevel,
                product.UnitSymbol);
        }

        return _mapper.Map<ProductDto>(product);
    }

    /// <inheritdoc/>
    public async Task UpdateProductAsync(int id, UpdateProductDto dto)
    {
        var product = await _productRepository.GetByIdAsync(id);
        if (product == null)
        {
            throw new NotFoundException("Ürün", id);
        }

        if (await _productRepository.CodeExistsAsync(dto.Code, id))
        {
            // Batch 6 fix#8 — aktif/pasif çakışma ayrımı (net mesaj).
            var activeConflict = await _productRepository.CodeExistsActiveAsync(dto.Code, id);
            throw new ValidationException(activeConflict
                ? "Ürün kodu zaten kullanılıyor."
                : "Bu ürün kodu, silinmiş (pasif) bir üründe kullanılıyor. Farklı bir kod seçin.");
        }

        if (!await _categoryRepository.ExistsAsync(dto.CategoryId))
        {
            throw new NotFoundException("Kategori", dto.CategoryId);
        }

        var productCode = ProductCode.Create(dto.Code);
        var barcode = !string.IsNullOrWhiteSpace(dto.Barcode)
            ? Barcode.Create(dto.Barcode)
            : null;
        await EnsureBarcodeAvailableAsync(barcode, id);
        var unitPrice = Money.CreateTurkishLira(dto.UnitPrice);

        // FON-15: eski formla kaydetme, arada yapılan düzenlemeyi ezmesin.
        if (dto.CatalogVersion is int catalogVersion)
        {
            _unitOfWork.ExpectOriginalValue(product, nameof(Product.CatalogVersion), catalogVersion);
        }

        product.Update(
            productCode,
            dto.Name,
            dto.Description,
            barcode,
            dto.CategoryId,
            unitPrice,
            dto.MinStockLevel,
            dto.UnitId.HasValue && dto.UnitId.Value != product.UnitId
                ? (await GetActiveUnitAsync(dto.UnitId.Value)).Id
                : null);

        // Audit High #7: IsActive artık update DTO'sunda yok; düzenleme aktifliği
        // değiştirmez (kazara pasifleştirme/veri kaybı engellendi). Pasifleştirme
        // yalnızca DeleteProductAsync ile yapılır.

        await _productRepository.UpdateAsync(product);
        await _unitOfWork.SaveChangesAsync();
    }

    /// <inheritdoc/>
    public async Task DeleteProductAsync(int id, string? reason = null)
    {
        var product = await _productRepository.GetByIdAsync(id);
        if (product == null)
        {
            throw new NotFoundException("Ürün", id);
        }

        product.Deactivate(reason ?? "Kullanıcı tarafından silindi");

        await _productRepository.UpdateAsync(product);
        await _unitOfWork.SaveChangesAsync();
    }

    // İÇE-02: barkod tekilliği DB'de (unique index) patlayınca 409 "Veritabanı güncelleme hatası"
    // dönüyor ve içe aktarma yarıda kalıyordu; önce net bir doğrulama hatası verilir.
    private async Task EnsureBarcodeAvailableAsync(Barcode? barcode, int? excludeId = null)
    {
        if (barcode != null && await _productRepository.BarcodeExistsAsync(barcode.Value, excludeId))
        {
            throw new ValidationException($"Barkod başka bir üründe kullanılıyor: {barcode.Value}");
        }
    }

    // FON-18: ürüne yalnızca var olan ve aktif bir birim atanabilir.
    private async Task<UnitOfMeasure> GetActiveUnitAsync(int unitId)
    {
        var unit = await _unitRepository.GetByIdAsync(unitId)
            ?? throw new NotFoundException("Birim", unitId);
        if (!unit.IsActive)
            throw new ValidationException($"'{unit.Name}' birimi pasif; başka bir birim seçin.");
        return unit;
    }
}
