using EstokDemo.Core.Domain.ValueObjects;
using Xunit;

namespace EstokDemo.Tests.Unit.Domain.ValueObjects;

public class MoneyTests
{
    [Fact]
    public void CreateTurkishLira_ShouldCreate_WithValidAmount()
    {
        // Arrange
        var amount = 100.50m;

        // Act
        var money = Money.CreateTurkishLira(amount);

        // Assert
        Assert.Equal(amount, money.Amount);
        Assert.Equal("TRY", money.Currency);
    }

    [Fact]
    public void CreateTurkishLira_ShouldAccept_ZeroAmount()
    {
        // Act
        var money = Money.CreateTurkishLira(0);

        // Assert
        Assert.Equal(0, money.Amount);
        Assert.Equal("TRY", money.Currency);
    }

    [Fact]
    public void CreateTurkishLira_ShouldThrow_WhenAmountIsNegative()
    {
        // Act & Assert
        Assert.Throws<ArgumentException>(() =>
            Money.CreateTurkishLira(-10));
    }

    [Fact]
    public void MultiplyOperator_ShouldReturnCorrectResult()
    {
        // Arrange
        var money = Money.CreateTurkishLira(50);

        // Act
        var result = money * 3;

        // Assert
        Assert.Equal(150, result.Amount);
        Assert.Equal("TRY", result.Currency);
    }

    [Fact]
    public void MultiplyOperator_ShouldWorkWithZero()
    {
        // Arrange
        var money = Money.CreateTurkishLira(100);

        // Act
        var result = money * 0;

        // Assert
        Assert.Equal(0, result.Amount);
    }

    [Fact]
    public void ImplicitDecimalConversion_ShouldReturnAmount()
    {
        // Arrange
        var money = Money.CreateTurkishLira(75.25m);

        // Act
        decimal amount = money;

        // Assert
        Assert.Equal(75.25m, amount);
    }

    [Fact]
    public void Equality_ShouldBeTrue_ForSameValues()
    {
        // Arrange
        var money1 = Money.CreateTurkishLira(100);
        var money2 = Money.CreateTurkishLira(100);

        // Assert
        Assert.Equal(money1, money2);
    }

    [Fact]
    public void Equality_ShouldBeFalse_ForDifferentAmounts()
    {
        // Arrange
        var money1 = Money.CreateTurkishLira(100);
        var money2 = Money.CreateTurkishLira(200);

        // Assert
        Assert.NotEqual(money1, money2);
    }

    [Fact]
    public void CreateTurkishLira_ShouldAccept_SmallAmount()
    {
        // Act
        var money = Money.CreateTurkishLira(0.01m);

        // Assert
        Assert.Equal(0.01m, money.Amount);
    }

    [Fact]
    public void CreateTurkishLira_ShouldAccept_OneAmount()
    {
        // Act
        var money = Money.CreateTurkishLira(1m);

        // Assert
        Assert.Equal(1m, money.Amount);
    }

    [Fact]
    public void CreateTurkishLira_ShouldAccept_DecimalAmount()
    {
        // Act
        var money = Money.CreateTurkishLira(100.99m);

        // Assert
        Assert.Equal(100.99m, money.Amount);
    }

    [Fact]
    public void CreateTurkishLira_ShouldAccept_LargeAmount()
    {
        // Act
        var money = Money.CreateTurkishLira(9999999.99m);

        // Assert
        Assert.Equal(9999999.99m, money.Amount);
    }
}
