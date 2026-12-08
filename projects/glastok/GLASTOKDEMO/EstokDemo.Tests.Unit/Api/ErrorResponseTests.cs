using EstokDemo.Application.DTOs;
using Xunit;

namespace EstokDemo.Tests.Unit.Api;

/// <summary>
/// Tests for ErrorResponseDto standardization
/// </summary>
public class ErrorResponseTests
{
    [Fact]
    public void Create_ShouldSetAllProperties()
    {
        // Act
        var error = ErrorResponseDto.Create("TEST_CODE", "Test message", "Test details");

        // Assert
        Assert.Equal("TEST_CODE", error.Code);
        Assert.Equal("Test message", error.Message);
        Assert.Equal("Test details", error.Details);
    }

    [Fact]
    public void ValidationError_ShouldSetCorrectCode()
    {
        // Act
        var error = ErrorResponseDto.ValidationError("Invalid input");

        // Assert
        Assert.Equal("VALIDATION_ERROR", error.Code);
        Assert.Equal("Invalid input", error.Message);
    }

    [Fact]
    public void NotFound_ShouldSetCorrectCode()
    {
        // Act
        var error = ErrorResponseDto.NotFound("Resource not found");

        // Assert
        Assert.Equal("NOT_FOUND", error.Code);
        Assert.Equal("Resource not found", error.Message);
    }

    [Fact]
    public void Conflict_ShouldSetCorrectCode()
    {
        // Act
        var error = ErrorResponseDto.Conflict("Duplicate entry");

        // Assert
        Assert.Equal("CONFLICT", error.Code);
        Assert.Equal("Duplicate entry", error.Message);
    }

    [Fact]
    public void InternalError_ShouldSetCorrectCode()
    {
        // Act
        var error = ErrorResponseDto.InternalError("Server error", "Stack trace here");

        // Assert
        Assert.Equal("INTERNAL_ERROR", error.Code);
        Assert.Equal("Server error", error.Message);
        Assert.Equal("Stack trace here", error.Details);
    }

    [Fact]
    public void Unauthorized_ShouldSetCorrectCode()
    {
        // Act
        var error = ErrorResponseDto.Unauthorized();

        // Assert
        Assert.Equal("UNAUTHORIZED", error.Code);
        Assert.Equal("Yetkilendirme gerekli", error.Message);
    }

    [Fact]
    public void Forbidden_ShouldSetCorrectCode()
    {
        // Act
        var error = ErrorResponseDto.Forbidden();

        // Assert
        Assert.Equal("FORBIDDEN", error.Code);
        Assert.Equal("Bu işlem için yetkiniz yok", error.Message);
    }
}
