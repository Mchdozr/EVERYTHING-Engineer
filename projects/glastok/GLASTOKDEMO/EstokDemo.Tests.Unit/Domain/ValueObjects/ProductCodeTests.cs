using EstokDemo.Core.Domain.ValueObjects;
using Xunit;

namespace EstokDemo.Tests.Unit.Domain.ValueObjects;

public class ProductCodeTests
{
    [Fact]
    public void Create_ShouldCreate_WithValidCode()
    {
        // Arrange
        var code = "PROD-001";

        // Act
        var productCode = ProductCode.Create(code);

        // Assert
        Assert.Equal(code, productCode.Value);
    }

    [Fact]
    public void Create_ShouldThrow_WhenCodeIsNull()
    {
        // Act & Assert
        Assert.Throws<ArgumentException>(() =>
            ProductCode.Create(null!));
    }

    [Fact]
    public void Create_ShouldThrow_WhenCodeIsEmpty()
    {
        // Act & Assert
        Assert.Throws<ArgumentException>(() =>
            ProductCode.Create(string.Empty));
    }

    [Fact]
    public void Create_ShouldThrow_WhenCodeIsWhitespace()
    {
        // Act & Assert
        Assert.Throws<ArgumentException>(() =>
            ProductCode.Create("   "));
    }

    [Fact]
    public void Create_ShouldThrow_WhenCodeExceeds50Characters()
    {
        // Arrange
        var longCode = new string('A', 51);

        // Act & Assert
        Assert.Throws<ArgumentException>(() =>
            ProductCode.Create(longCode));
    }

    [Fact]
    public void Create_ShouldAccept_ExactlyMaxLength()
    {
        // Arrange
        var maxLengthCode = new string('A', 50);

        // Act
        var productCode = ProductCode.Create(maxLengthCode);

        // Assert
        Assert.Equal(50, productCode.Value.Length);
    }

    [Fact]
    public void ImplicitStringConversion_ShouldReturnValue()
    {
        // Arrange
        var productCode = ProductCode.Create("TEST-123");

        // Act
        string value = productCode;

        // Assert
        Assert.Equal("TEST-123", value);
    }

    [Fact]
    public void ImplicitProductCodeConversion_ShouldCreateFromString()
    {
        // Arrange
        string codeString = "ABC-999";

        // Act
        ProductCode productCode = codeString;

        // Assert
        Assert.Equal(codeString, productCode.Value);
    }

    [Fact]
    public void ToString_ShouldReturnValue()
    {
        // Arrange
        var productCode = ProductCode.Create("CODE-XYZ");

        // Act
        var result = productCode.ToString();

        // Assert
        Assert.Equal("CODE-XYZ", result);
    }

    [Fact]
    public void Equality_ShouldBeTrue_ForSameValues()
    {
        // Arrange
        var code1 = ProductCode.Create("SAME-001");
        var code2 = ProductCode.Create("SAME-001");

        // Assert
        Assert.Equal(code1, code2);
    }

    [Fact]
    public void Equality_ShouldBeFalse_ForDifferentValues()
    {
        // Arrange
        var code1 = ProductCode.Create("CODE-001");
        var code2 = ProductCode.Create("CODE-002");

        // Assert
        Assert.NotEqual(code1, code2);
    }

    [Theory]
    [InlineData("A")]
    [InlineData("123")]
    [InlineData("PRODUCT-CODE-123")]
    [InlineData("special_chars-123")]
    public void Create_ShouldAccept_VariousValidCodes(string code)
    {
        // Act
        var productCode = ProductCode.Create(code);

        // Assert
        Assert.Equal(code, productCode.Value);
    }
}
