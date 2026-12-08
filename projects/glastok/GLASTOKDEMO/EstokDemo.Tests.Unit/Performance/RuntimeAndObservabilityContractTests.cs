using Xunit;

namespace EstokDemo.Tests.Unit.Performance;

public sealed class RuntimeAndObservabilityContractTests
{
    [Fact]
    public void ResponsiveTable_RendersSingleView()
    {
        var table = Read("EstokDemo.Blazor", "Components", "Shared", "ResponsiveTable.razor");
        Assert.Contains("else if (_isMobile)", table);
        Assert.Contains("glasstockViewport.isMobile", table);
        Assert.DoesNotContain("Both the desktop <table> and the mobile <ul> are always rendered", table);
    }

    [Fact]
    public void NotificationDropdown_DoesNotPollListWhenClosed_AndUsesAdaptiveCountInterval()
    {
        var dropdown = Read("EstokDemo.Blazor", "Components", "Shared", "NotificationDropdown.razor");
        Assert.Contains("MinCountIntervalMs = 60000", dropdown);
        Assert.Contains("MaxCountIntervalMs = 300000", dropdown);
        Assert.DoesNotContain("new System.Timers.Timer(30000)", dropdown);
        var normalized = dropdown.Replace("\r\n", "\n");
        Assert.DoesNotContain("await LoadNotifications();\n        await UpdateCount();", normalized);
    }

    [Fact]
    public void BlazorHttpClient_RetriesGetOnly_WithJitterCircuitAndFiveMbBuffer()
    {
        var program = Read("EstokDemo.Blazor", "Program.cs");
        Assert.Contains("retryCount: 2", program);
        Assert.Contains("Random.Shared.Next", program);
        Assert.Contains("CircuitBreakerAsync", program);
        Assert.Contains("request.Method == HttpMethod.Get || request.Method == HttpMethod.Head", program);
        Assert.Contains("MaxResponseContentBufferSize = 5 * 1024 * 1024", program);
        Assert.DoesNotContain("retryCount: 3", program);
        Assert.DoesNotContain("MaxResponseContentBufferSize = 25 * 1024 * 1024", program);
    }

    [Fact]
    public void InvoicePdf_StreamsThroughDownloadProxy()
    {
        var program = Read("EstokDemo.Blazor", "Program.cs");
        var invoices = Read("EstokDemo.Blazor", "Components", "Pages", "Invoices.razor");
        var detail = Read("EstokDemo.Blazor", "Components", "Pages", "InvoiceDetail.razor");
        Assert.Contains("/downloads/invoices/{id:int}/pdf", program);
        Assert.Contains("glasstockDownloads.downloadAuthorizedStream", invoices);
        Assert.Contains("glasstockDownloads.downloadAuthorizedStream", detail);
        Assert.DoesNotContain("openPdfBase64", invoices);
        Assert.DoesNotContain("GetInvoicePdfAsync", invoices);
        Assert.DoesNotContain("GetInvoicePdfAsync", detail);
    }

    [Fact]
    public void ProductionCompose_DisablesAutoMigrationByDefault_AndPinsSqlEdge()
    {
        var compose = Read("docker-compose.prod.yml");
        var plesk = Read("docker-compose.plesk.yml");
        var api = Read("EstokDemo.API", "Program.cs");
        var otel = Read("EstokDemo.API", "Telemetry", "ObservabilityExtensions.cs");
        Assert.Contains("ENABLE_AUTO_MIGRATION: ${ENABLE_AUTO_MIGRATION:-false}", compose);
        Assert.Contains("mcr.microsoft.com/azure-sql-edge:1.0.7", plesk);
        Assert.Contains("await EnsureSchemaUpdatesAsync(app);", api);
        Assert.Contains("AddTelegramOutbox", Read("EstokDemo.Infrastructure", "Migrations", "20260901145538_AddTelegramOutbox.cs"));
        Assert.Contains("ENABLE_METRICS", otel);
        Assert.Contains("AddOpenTelemetry", otel);
        Assert.Contains("FilterHttpRequestMessage", otel);
    }

    private static string Read(params string[] parts)
        => File.ReadAllText(Path.Combine(new[] { FindProjectRoot() }.Concat(parts).ToArray()));

    private static string FindProjectRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "EstokDemo.Blazor")))
                return directory.FullName;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Solution root not found.");
    }
}
