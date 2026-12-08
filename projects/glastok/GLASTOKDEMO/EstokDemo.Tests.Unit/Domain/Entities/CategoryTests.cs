using EstokDemo.Core.Entities;
using Xunit;

namespace EstokDemo.Tests.Unit.Domain.Entities;

public class CategoryTests
{
    [Fact]
    public void Category_ShouldInitialize_WithDefaultValues()
    {
        // Act
        var category = new Category();

        // Assert
        Assert.Equal(0, category.Id);
        Assert.Equal(string.Empty, category.Name);
        Assert.Null(category.Description);
        Assert.True(category.IsActive);
        Assert.True(category.CreatedAt <= DateTime.UtcNow);
        Assert.Null(category.UpdatedAt);
        Assert.Empty(category.Products);
    }

    [Fact]
    public void Category_ShouldSetProperties_Correctly()
    {
        // Arrange & Act
        var category = new Category
        {
            Id = 1,
            Name = "Electronics",
            Description = "Electronic devices and accessories",
            IsActive = true
        };

        // Assert
        Assert.Equal(1, category.Id);
        Assert.Equal("Electronics", category.Name);
        Assert.Equal("Electronic devices and accessories", category.Description);
        Assert.True(category.IsActive);
    }

    [Fact]
    public void Category_ShouldAllowNullDescription()
    {
        // Arrange & Act
        var category = new Category
        {
            Id = 1,
            Name = "Test Category",
            Description = null
        };

        // Assert
        Assert.Null(category.Description);
    }

    [Fact]
    public void Category_ShouldBeDeactivated()
    {
        // Arrange
        var category = new Category
        {
            Id = 1,
            Name = "Test Category",
            IsActive = true
        };

        // Act
        category.IsActive = false;

        // Assert
        Assert.False(category.IsActive);
    }

    [Fact]
    public void Category_Products_ShouldBeEmptyByDefault()
    {
        // Arrange & Act
        var category = new Category();

        // Assert
        Assert.NotNull(category.Products);
        Assert.Empty(category.Products);
    }

    [Fact]
    public void Category_ShouldUpdateUpdatedAt()
    {
        // Arrange
        var category = new Category
        {
            Id = 1,
            Name = "Test Category"
        };

        // Act
        category.UpdatedAt = DateTime.UtcNow;

        // Assert
        Assert.NotNull(category.UpdatedAt);
    }
}
