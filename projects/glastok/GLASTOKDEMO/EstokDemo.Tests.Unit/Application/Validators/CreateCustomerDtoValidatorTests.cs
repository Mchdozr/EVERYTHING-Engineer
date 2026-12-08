using EstokDemo.Application.DTOs;
using EstokDemo.Application.Validators;
using FluentValidation.TestHelper;
using Xunit;

namespace EstokDemo.Tests.Unit.Application.Validators;

public class CreateCustomerDtoValidatorTests
{
    private readonly CreateCustomerDtoValidator _validator = new();

    private static CreateCustomerDto Individual(string? taxNumber = null) => new()
    {
        Type = 1,
        Name = "Ali Veli",
        TaxNumber = taxNumber
    };

    private static CreateCustomerDto Corporate(string? taxNumber = "1234567890",
        string? companyName = "Acme Ltd", string? taxOffice = "Beşiktaş") => new()
    {
        Type = 2,
        Name = "Acme",
        CompanyName = companyName,
        TaxNumber = taxNumber,
        TaxOffice = taxOffice
    };

    [Fact]
    public void Individual_WithoutTaxNumber_IsValid()
    {
        var result = _validator.TestValidate(Individual());
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Individual_WithValidTcKimlik_IsValid()
    {
        var result = _validator.TestValidate(Individual("12345678901"));
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData("123")]              // çok kısa
    [InlineData("123456789012")]     // çok uzun
    [InlineData("1234567890A")]      // harf içeriyor
    public void Individual_WithInvalidTaxNumber_HasError(string tax)
    {
        var result = _validator.TestValidate(Individual(tax));
        result.ShouldHaveValidationErrorFor(x => x.TaxNumber);
    }

    [Fact]
    public void Corporate_WithAllFields_IsValid()
    {
        var result = _validator.TestValidate(Corporate());
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Corporate_WithoutTaxNumber_HasError()
    {
        var result = _validator.TestValidate(Corporate(taxNumber: null));
        result.ShouldHaveValidationErrorFor(x => x.TaxNumber);
    }

    [Fact]
    public void Corporate_WithoutTaxOffice_HasError()
    {
        var result = _validator.TestValidate(Corporate(taxOffice: null));
        result.ShouldHaveValidationErrorFor(x => x.TaxOffice);
    }

    [Fact]
    public void Corporate_WithoutCompanyName_HasError()
    {
        var result = _validator.TestValidate(Corporate(companyName: null));
        result.ShouldHaveValidationErrorFor(x => x.CompanyName);
    }

    [Theory]
    [InlineData("123")]               // 3 hane (10 değil)
    [InlineData("12345678901")]       // 11 hane (TC formatı, VKN değil)
    [InlineData("123456789A")]        // harf
    public void Corporate_WithInvalidVkn_HasError(string vkn)
    {
        var result = _validator.TestValidate(Corporate(taxNumber: vkn));
        result.ShouldHaveValidationErrorFor(x => x.TaxNumber);
    }

    [Fact]
    public void EmptyName_HasError()
    {
        var dto = Individual();
        dto.Name = "";
        var result = _validator.TestValidate(dto);
        result.ShouldHaveValidationErrorFor(x => x.Name);
    }

    [Fact]
    public void InvalidEmail_HasError()
    {
        var dto = Individual();
        dto.Email = "not-an-email";
        var result = _validator.TestValidate(dto);
        result.ShouldHaveValidationErrorFor(x => x.Email);
    }

    [Fact]
    public void InvalidType_HasError()
    {
        var dto = Individual();
        dto.Type = 5;
        var result = _validator.TestValidate(dto);
        result.ShouldHaveValidationErrorFor(x => x.Type);
    }
}
