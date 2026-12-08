using EstokDemo.Application.DTOs;
using EstokDemo.Core.Entities;
using Xunit;

namespace EstokDemo.Tests.Unit.Application;

/// <summary>FON-13: faturaya yazılan satıcı/alıcı kopyası JSON'dan aynen geri okunur.</summary>
public sealed class InvoicePartySnapshotTests
{
    [Fact]
    public void Snapshot_RoundTripsAllPrintedFields()
    {
        var party = InvoicePartyDto.FromCustomer(new Customer
        {
            Name = "Çağrı Öztürk",
            TaxNumber = "12345678901",
            TaxOffice = "Kadıköy",
            Address = "Şehit Sok. 3/5",
            District = "Kadıköy",
            City = "İstanbul",
            PostalCode = "34710",
            Phone = "05321112233"
        });

        var json = party.ToSnapshotJson();
        var restored = InvoicePartyDto.FromSnapshotJson(json);

        Assert.Contains("Çağrı Öztürk", json); // Türkçe karakterler kaçışsız
        Assert.NotNull(restored);
        Assert.Equal(party.Title, restored!.Title);
        Assert.Equal(party.TaxNumber, restored.TaxNumber);
        Assert.Equal(party.TaxOffice, restored.TaxOffice);
        Assert.Equal(party.AddressLines, restored.AddressLines);
        Assert.Equal(party.Phone, restored.Phone);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void EmptySnapshot_IsNull(string? json) => Assert.Null(InvoicePartyDto.FromSnapshotJson(json));
}
