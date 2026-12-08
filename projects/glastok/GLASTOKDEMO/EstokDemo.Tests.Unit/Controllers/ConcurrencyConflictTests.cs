using System.Security.Claims;
using System.Text;
using EstokDemo.API.Controllers;
using EstokDemo.API.Middleware;
using EstokDemo.Application.Services;
using EstokDemo.Shared.DTOs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace EstokDemo.Tests.Unit.Controllers;

/// <summary>
/// EŞZ-02 / EŞZ-03 — çakışma ve tekillik istisnaları controller'larda 500'e dönmemeli;
/// GlobalExceptionHandlerMiddleware'e ulaşıp 409 olmalı.
/// </summary>
public sealed class ConcurrencyConflictTests
{
    private static InvoicesController InvoicesController(IInvoiceService service)
    {
        var permissions = new UserPermissionsDto { CanIssueInvoices = true };
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, "1"),
            new Claim("permissions", System.Text.Json.JsonSerializer.Serialize(permissions))
        ], "test"));

        return new InvoicesController(
            service,
            Mock.Of<IInvoicePdfService>(),
            NullLogger<InvoicesController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = user } }
        };
    }

    [Fact]
    public async Task ParallelIssue_ConcurrencyException_ReachesMiddleware_Not500()
    {
        // Aynı faturaya çift "Kes": kaybeden istek önceden controller'da 500 dönüyordu.
        var service = new Mock<IInvoiceService>();
        service.Setup(s => s.IssueInvoiceAsync(7)).ThrowsAsync(new DbUpdateConcurrencyException("rowversion"));

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => InvoicesController(service.Object).IssueInvoice(7));
    }

    [Theory]
    [InlineData(typeof(DbUpdateConcurrencyException), "aynı anda")]
    [InlineData(typeof(DbUpdateException), "Veritabanı")]
    public async Task Middleware_MapsDbUpdateExceptions_To409(Type exceptionType, string messagePart)
    {
        var exception = (Exception)Activator.CreateInstance(exceptionType, "db")!;
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var middleware = new GlobalExceptionHandlerMiddleware(
            _ => throw exception,
            NullLogger<GlobalExceptionHandlerMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body, Encoding.UTF8).ReadToEndAsync();
        Assert.Equal(StatusCodes.Status409Conflict, context.Response.StatusCode);
        using var json = System.Text.Json.JsonDocument.Parse(body);
        Assert.Contains(messagePart, json.RootElement.GetProperty("message").GetString());
    }

    [Fact]
    public async Task DeleteCategoryWithProducts_ValidationReachesMiddleware_Not500()
    {
        // FON-02: servis "ürünleri başka kategoriye taşıyın" diyordu, controller bunu 500 yapıyordu.
        var service = new Mock<EstokDemo.Application.Services.ICategoryService>();
        service.Setup(s => s.GetCategoryByIdAsync(3)).ReturnsAsync(new EstokDemo.Application.DTOs.CategoryDto { Id = 3, Name = "LED" });
        service.Setup(s => s.DeleteCategoryAsync(3))
            .ThrowsAsync(new EstokDemo.Core.Exceptions.ValidationException("Bu kategoride 2 aktif ürün var."));
        var permissions = new UserPermissionsDto { CanDeleteCategories = true };
        var controller = new CategoriesController(
            service.Object,
            Mock.Of<IAuditLogService>(),
            new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()),
            Microsoft.Extensions.Options.Options.Create(new EstokDemo.API.Options.CacheOptions()),
            NullLogger<CategoriesController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim("permissions", System.Text.Json.JsonSerializer.Serialize(permissions))], "test"))
                }
            }
        };

        await Assert.ThrowsAsync<EstokDemo.Core.Exceptions.ValidationException>(() => controller.DeleteCategory(3));
    }

    [Fact]
    public void Controllers_DoNotTurnDbUpdateExceptionsInto500()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "EstokDemo.API")))
            root = root.Parent;
        Assert.NotNull(root);

        foreach (var file in Directory.GetFiles(Path.Combine(root!.FullName, "EstokDemo.API", "Controllers"), "*.cs"))
        {
            var source = File.ReadAllText(file);
            Assert.DoesNotContain("return StatusCode(500, \"Veritabanı güncelleme hatası\")", source);
            Assert.DoesNotContain("catch (Exception ex)\n", source.Replace("\r\n", "\n"));
        }
    }
}
