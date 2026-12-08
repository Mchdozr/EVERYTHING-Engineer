using EstokDemo.Application.DTOs;
using EstokDemo.Application.Services;
using EstokDemo.Application.Validators;
using EstokDemo.Core.Domain.Events;
using EstokDemo.Core.Domain.ValueObjects;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Exceptions;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.Repositories;
using EstokDemo.Tests.Unit.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace EstokDemo.Tests.Unit.Application.Services;

/// <summary>ÜRN-04: birim yönetimi kuralları.</summary>
public sealed class UnitOfMeasureServiceTests : IDisposable
{
    private readonly ApplicationDbContext _ctx;

    public UnitOfMeasureServiceTests()
    {
        _ctx = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        TestUnits.AddDefaults(_ctx);
        _ctx.Products.Add(new Product
        {
            Code = ProductCode.Create("SRT-1"),
            Name = "Şerit",
            CategoryId = 1,
            UnitPrice = Money.CreateTurkishLira(1m),
            UnitId = TestUnits.Metre.Id
        });
        _ctx.SaveChanges();
    }

    public void Dispose() => _ctx.Dispose();

    private UnitOfMeasureService Sut()
    {
        var dispatcher = new Mock<IDomainEventDispatcher>();
        dispatcher.Setup(d => d.DispatchAsync(It.IsAny<IDomainEvent>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        return new UnitOfMeasureService(
            new UnitOfMeasureRepository(_ctx),
            new UnitOfWork(_ctx, dispatcher.Object, NullLogger<UnitOfWork>.Instance),
            new SaveUnitOfMeasureDtoValidator());
    }

    [Fact]
    public async Task Create_NormalizesCode_AndRejectsDuplicate()
    {
        var created = await Sut().CreateAsync(new SaveUnitOfMeasureDto { Code = "cift", Name = "Çift", Symbol = "çift", DecimalPlaces = 0 });
        Assert.Equal("CIFT", created.Code);

        var error = await Assert.ThrowsAsync<ValidationException>(() =>
            Sut().CreateAsync(new SaveUnitOfMeasureDto { Code = "CIFT", Name = "Çift 2", Symbol = "çf" }));
        Assert.Contains("zaten var", error.Message);
    }

    [Fact]
    public async Task UnitInUse_CannotLoseDecimals_ButCanGainOrRename()
    {
        var metre = TestUnits.Metre;
        await Assert.ThrowsAsync<ValidationException>(() => Sut().UpdateAsync(metre.Id,
            new SaveUnitOfMeasureDto { Code = "M", Name = "Metre", Symbol = "m", DecimalPlaces = 0, IsActive = true }));

        var updated = await Sut().UpdateAsync(metre.Id,
            new SaveUnitOfMeasureDto { Code = "M", Name = "Metre (mm)", Symbol = "m", DecimalPlaces = 3, IsActive = true });
        Assert.Equal((3, "Metre (mm)"), (updated.DecimalPlaces, updated.Name));
    }

    [Fact]
    public async Task DefaultUnit_CannotBeDeactivated() =>
        await Assert.ThrowsAsync<ValidationException>(() => Sut().UpdateAsync(UnitOfMeasure.DefaultId,
            new SaveUnitOfMeasureDto { Code = "ADET", Name = "Adet", Symbol = "adet", DecimalPlaces = 0, IsActive = false }));
}
