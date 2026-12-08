namespace EstokDemo.Core.Interfaces;

public interface IEInvoiceGatewayFactory
{
    IEInvoiceGateway Create(string integratorType, GatewayCredentials credentials);
}

public record GatewayCredentials(
    string? Username,
    string? Password,
    string? ApiKey,
    string? BaseUrl,
    string SenderTaxNumber,
    string? SenderAlias,
    bool IsProduction
);
