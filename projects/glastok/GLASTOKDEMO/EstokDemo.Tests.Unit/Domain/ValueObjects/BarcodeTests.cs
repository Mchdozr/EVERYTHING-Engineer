using EstokDemo.Core.Domain.ValueObjects;
using Xunit;

namespace EstokDemo.Tests.Unit.Domain.ValueObjects;

public class BarcodeTests
{
    [Fact]
    public void Create_ShouldDetect_EAN13Barcode()
    {
        // Arrange - 13 digits
        var barcodeValue = "1234567890123";

        // Act
        var barcode = Barcode.Create(barcodeValue);

        // Assert
        Assert.Equal(barcodeValue, barcode.Value);
        Assert.Equal(BarcodeType.EAN13, barcode.Type);
    }

    [Fact]
    public void Create_ShouldDetect_EAN8Barcode()
    {
        // Arrange - 8 digits
        var barcodeValue = "12345678";

        // Act
        var barcode = Barcode.Create(barcodeValue);

        // Assert
        Assert.Equal(barcodeValue, barcode.Value);
        Assert.Equal(BarcodeType.EAN8, barcode.Type);
    }

    [Fact]
    public void Create_ShouldDetect_UPCABarcode()
    {
        // Arrange - 12 digits
        var barcodeValue = "123456789012";

        // Act
        var barcode = Barcode.Create(barcodeValue);

        // Assert
        Assert.Equal(barcodeValue, barcode.Value);
        Assert.Equal(BarcodeType.UPCA, barcode.Type);
    }

    [Fact]
    public void Create_ShouldDetect_Code128Barcode()
    {
        // Arrange - alphanumeric
        var barcodeValue = "ABC123XYZ";

        // Act
        var barcode = Barcode.Create(barcodeValue);

        // Assert
        Assert.Equal(barcodeValue, barcode.Value);
        Assert.Equal(BarcodeType.Code128, barcode.Type);
    }

    [Fact]
    public void Create_ShouldDetect_OtherBarcodeType_ForNonStandardDigitLength()
    {
        // Arrange - 10 digits (not EAN13, EAN8, or UPCA)
        var barcodeValue = "1234567890";

        // Act
        var barcode = Barcode.Create(barcodeValue);

        // Assert
        Assert.Equal(barcodeValue, barcode.Value);
        Assert.Equal(BarcodeType.Other, barcode.Type);
    }

    [Fact]
    public void Create_ShouldThrow_WhenBarcodeIsNull()
    {
        // Act & Assert
        Assert.Throws<ArgumentException>(() =>
            Barcode.Create(null!));
    }

    [Fact]
    public void Create_ShouldThrow_WhenBarcodeIsEmpty()
    {
        // Act & Assert
        Assert.Throws<ArgumentException>(() =>
            Barcode.Create(string.Empty));
    }

    [Fact]
    public void Create_ShouldThrow_WhenBarcodeIsWhitespace()
    {
        // Act & Assert
        Assert.Throws<ArgumentException>(() =>
            Barcode.Create("   "));
    }

    [Fact]
    public void Create_ShouldThrow_WhenBarcodeExceeds100Characters()
    {
        // Arrange
        var longBarcode = new string('1', 101);

        // Act & Assert
        Assert.Throws<ArgumentException>(() =>
            Barcode.Create(longBarcode));
    }

    [Fact]
    public void Create_ShouldTrimWhitespace()
    {
        // Arrange
        var barcodeWithSpaces = "  1234567890123  ";

        // Act
        var barcode = Barcode.Create(barcodeWithSpaces);

        // Assert
        Assert.Equal("1234567890123", barcode.Value);
    }

    [Fact]
    public void ImplicitStringConversion_ShouldReturnValue()
    {
        // Arrange
        var barcode = Barcode.Create("1234567890123");

        // Act
        string value = barcode;

        // Assert
        Assert.Equal("1234567890123", value);
    }

    [Fact]
    public void ImplicitBarcodeConversion_ShouldCreateFromString()
    {
        // Arrange
        string barcodeString = "TESTBARCODE123";

        // Act
        Barcode barcode = barcodeString;

        // Assert
        Assert.Equal(barcodeString, barcode.Value);
    }

    [Fact]
    public void ToString_ShouldReturnValueAndType()
    {
        // Arrange
        var barcode = Barcode.Create("1234567890123");

        // Act
        var result = barcode.ToString();

        // Assert
        Assert.Contains("1234567890123", result);
        Assert.Contains("EAN13", result);
    }

    [Fact]
    public void Equality_ShouldBeTrue_ForSameValues()
    {
        // Arrange
        var barcode1 = Barcode.Create("1234567890123");
        var barcode2 = Barcode.Create("1234567890123");

        // Assert
        Assert.Equal(barcode1, barcode2);
    }

    [Fact]
    public void Equality_ShouldBeFalse_ForDifferentValues()
    {
        // Arrange
        var barcode1 = Barcode.Create("1234567890123");
        var barcode2 = Barcode.Create("9876543210123");

        // Assert
        Assert.NotEqual(barcode1, barcode2);
    }

    [Fact]
    public void BarcodeType_EnumValues_ShouldExist()
    {
        // Assert all barcode types are defined
        Assert.True(Enum.IsDefined(typeof(BarcodeType), BarcodeType.EAN13));
        Assert.True(Enum.IsDefined(typeof(BarcodeType), BarcodeType.EAN8));
        Assert.True(Enum.IsDefined(typeof(BarcodeType), BarcodeType.UPCA));
        Assert.True(Enum.IsDefined(typeof(BarcodeType), BarcodeType.Code128));
        Assert.True(Enum.IsDefined(typeof(BarcodeType), BarcodeType.Other));
    }
}
