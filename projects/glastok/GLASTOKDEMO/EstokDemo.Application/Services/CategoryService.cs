using AutoMapper;
using EstokDemo.Application.DTOs;
using EstokDemo.Core.Domain.Specifications;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Exceptions;
using EstokDemo.Core.Interfaces;

namespace EstokDemo.Application.Services;

/// <summary>
/// Application service implementation for category operations.
/// </summary>
public class CategoryService : ICategoryService
{
    private readonly ICategoryRepository _categoryRepository;
    private readonly IProductRepository _productRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;

    public CategoryService(
        ICategoryRepository categoryRepository,
        IProductRepository productRepository,
        IUnitOfWork unitOfWork,
        IMapper mapper)
    {
        _categoryRepository = categoryRepository;
        _productRepository = productRepository;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
    }

    /// <inheritdoc/>
    public async Task<IEnumerable<CategoryDto>> GetCategoriesAsync()
    {
        var categories = await _categoryRepository.GetActiveAsync();
        return _mapper.Map<IEnumerable<CategoryDto>>(categories);
    }

    /// <inheritdoc/>
    public async Task<CategoryDto?> GetCategoryByIdAsync(int id)
    {
        var category = await _categoryRepository.GetByIdAsync(id);
        return category != null ? _mapper.Map<CategoryDto>(category) : null;
    }

    /// <inheritdoc/>
    public async Task<CategoryDto> CreateCategoryAsync(CreateCategoryDto dto)
    {
        // Check for duplicate category name - direct database check (more efficient)
        if (await _categoryRepository.NameExistsAsync(dto.Name))
        {
            throw new ValidationException("Bu kategori adı zaten kullanılıyor.");
        }

        var category = new Category
        {
            Name = dto.Name,
            Description = dto.Description,
            IsActive = true
        };

        await _categoryRepository.AddAsync(category);
        await _unitOfWork.SaveChangesAsync();

        return _mapper.Map<CategoryDto>(category);
    }

    /// <inheritdoc/>
    public async Task UpdateCategoryAsync(int id, UpdateCategoryDto dto)
    {
        var category = await _categoryRepository.GetByIdAsync(id);
        if (category == null)
        {
            throw new NotFoundException("Kategori", id);
        }

        // Check for duplicate category name (excluding self) - direct database check (more efficient)
        if (await _categoryRepository.NameExistsAsync(dto.Name, id))
        {
            throw new ValidationException("Bu kategori adı zaten kullanılıyor.");
        }

        category.Name = dto.Name;
        category.Description = dto.Description;

        await _categoryRepository.UpdateAsync(category);
        await _unitOfWork.SaveChangesAsync();
    }

    /// <inheritdoc/>
    public async Task DeleteCategoryAsync(int id)
    {
        var category = await _categoryRepository.GetByIdAsync(id);
        if (category == null)
        {
            throw new NotFoundException("Kategori", id);
        }

        // Audit High #6: İçinde aktif ürün olan kategori silinirse ürünler öksüz kalıyor;
        // ürün düzenleme ekranı "Kategori bulunamadı" ile kilitleniyordu. Önce ürünleri
        // başka kategoriye taşımak gerektiğini söyleyerek silmeyi engelle.
        var productCount = await _productRepository.CountAsync(new ProductsByCategorySpecification(id));
        if (productCount > 0)
        {
            throw new ValidationException(
                $"Bu kategoride {productCount} aktif ürün var. Silmeden önce ürünleri başka bir kategoriye taşıyın.");
        }

        await _categoryRepository.DeleteAsync(id);
        await _unitOfWork.SaveChangesAsync();
    }
}

