using EstokDemo.Application.Services;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Enums;
using EstokDemo.Core.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace EstokDemo.Tests.Unit.Application.Services;

/// <summary>
/// Batch 6 fix#5 — bilinçli iptal edilmiş (Cancelled) bir e-fatura yeniden GİB'e
/// gönderilememeli; gönderilemeyen (Failed) durum ise yeniden kuyruğa alınabilmeli.
/// </summary>
public class EInvoiceOrchestratorTests
{
    private readonly Mock<IInvoiceRepository> _invoiceRepo = new();
    private readonly Mock<ICustomerRepository> _customerRepo = new();
    private readonly Mock<ICompanyProfileRepository> _companyRepo = new();
    private readonly Mock<IEInvoiceOutboxRepository> _outboxRepo = new();
    private readonly Mock<IEInvoiceGatewayFactory> _gatewayFactory = new();
    private readonly Mock<IUblTrXmlBuilder> _xmlBuilder = new();
    private readonly Mock<IEInvoiceXmlStorage> _xmlStorage = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    private EInvoiceOrchestrator CreateOrchestrator() => new(
        _invoiceRepo.Object, _customerRepo.Object, _companyRepo.Object,
        _outboxRepo.Object, _gatewayFactory.Object, _xmlBuilder.Object,
        _xmlStorage.Object, _unitOfWork.Object,
        NullLogger<EInvoiceOrchestrator>.Instance);

    private static Invoice IssuedInvoice(EInvoiceDocumentStatus docStatus) => new()
    {
        Id = 100,
        InvoiceNumber = "INV-00100",
        CustomerId = 1,
        WarehouseId = 1,
        Type = InvoiceType.Sales,
        Status = InvoiceStatus.Issued,
        EInvoiceDocumentStatus = docStatus
    };

    [Fact]
    public async Task SendEInvoiceAsync_CancelledDocument_ShouldRejectAndNotQueue()
    {
        // Arrange — Status=Issued ama EInvoiceDocumentStatus=Cancelled (bilinçli iptal).
        var invoice = IssuedInvoice(EInvoiceDocumentStatus.Cancelled);
        _invoiceRepo.Setup(r => r.GetByIdWithItemsAsync(100)).ReturnsAsync(invoice);

        // Act
        var response = await CreateOrchestrator().SendEInvoiceAsync(100);

        // Assert — reddedilmeli ve yeni outbox kaydı OLUŞTURULMAMALI.
        Assert.False(response.Success);
        Assert.NotEmpty(response.Errors);
        _outboxRepo.Verify(r => r.AddAsync(It.IsAny<EInvoiceOutbox>()), Times.Never);
        _unitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<System.Threading.CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SendEInvoiceAsync_FailedDocument_ShouldQueueResend()
    {
        // Arrange — gönderilemeyen (Failed) bir fatura yeniden kuyruğa alınabilmeli (karşı-test).
        var invoice = IssuedInvoice(EInvoiceDocumentStatus.Failed);
        _invoiceRepo.Setup(r => r.GetByIdWithItemsAsync(100)).ReturnsAsync(invoice);

        var company = new CompanyProfile
        {
            Id = 1,
            CompanyTitle = "Test A.Ş.",
            TaxNumber = "1234567890",
            InvoiceSeriesPrefix = "GLK"
        };
        _companyRepo.Setup(r => r.GetActiveAsync()).ReturnsAsync(company);

        var customer = new Customer
        {
            Id = 1,
            Name = "Müşteri Ltd.",
            TaxNumber = "9876543210",
            IsEInvoicePayer = false,
            IsActive = true
        };
        _customerRepo.Setup(r => r.GetByIdAsync(1)).ReturnsAsync(customer);

        _xmlBuilder
            .Setup(b => b.Build(It.IsAny<Invoice>(), It.IsAny<CompanyProfile>(),
                It.IsAny<Customer>(), It.IsAny<EInvoiceScenario>()))
            .Returns(new XmlBuildResult(true, "<Invoice/>", new List<string>(), new List<string>()));

        _outboxRepo.Setup(r => r.GetNextSequenceNumberAsync(It.IsAny<int>())).ReturnsAsync(1);
        _xmlStorage
            .Setup(s => s.SaveOutgoingXmlAsync(It.IsAny<Guid>(), It.IsAny<string>()))
            .ReturnsAsync("/tmp/out.xml");

        // Act
        var response = await CreateOrchestrator().SendEInvoiceAsync(100);

        // Assert — başarıyla kuyruğa alınmalı (outbox kaydı oluşturulmalı).
        Assert.True(response.Success);
        _outboxRepo.Verify(r => r.AddAsync(It.IsAny<EInvoiceOutbox>()), Times.Once);
    }
}
