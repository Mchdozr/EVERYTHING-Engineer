using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.EInvoice.Security;
using System.Net.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace EstokDemo.Infrastructure.EInvoice.Gateways;

public class EInvoiceGatewayFactory : IEInvoiceGatewayFactory
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ICredentialProtector _credentialProtector;

    public EInvoiceGatewayFactory(IServiceProvider serviceProvider, ICredentialProtector credentialProtector)
    {
        _serviceProvider = serviceProvider;
        _credentialProtector = credentialProtector;
    }

    public IEInvoiceGateway Create(string integratorType, GatewayCredentials credentials)
    {
        var resolvedCredentials = ResolveCredentials(credentials);
        return integratorType switch
        {
            "Mock" => new MockGateway(_serviceProvider.GetRequiredService<ILogger<MockGateway>>()),
            "Uyumsoft" => new UyumsoftGateway(
                new HttpClient(),
                resolvedCredentials,
                _serviceProvider.GetRequiredService<IConfiguration>(),
                _serviceProvider.GetRequiredService<ILogger<UyumsoftGateway>>()),
            _ => throw new NotSupportedException($"Bilinmeyen entegratör: {integratorType}")
        };
    }

    private GatewayCredentials ResolveCredentials(GatewayCredentials credentials)
    {
        return credentials with
        {
            Username = TryUnprotect(credentials.Username),
            Password = TryUnprotect(credentials.Password),
            ApiKey = TryUnprotect(credentials.ApiKey)
        };
    }

    private string? TryUnprotect(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        try
        {
            return _credentialProtector.Unprotect(value);
        }
        catch
        {
            return value;
        }
    }
}
