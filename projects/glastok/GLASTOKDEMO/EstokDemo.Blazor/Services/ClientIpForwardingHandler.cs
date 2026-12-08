using System.Net;
using Microsoft.AspNetCore.Http;

namespace EstokDemo.Blazor.Services;

/// <summary>
/// Blazor Server API çağrıları Docker ağından gider; API tüm kullanıcıları tek IP görür.
/// Gerçek tarayıcı IP'sini yalnızca güvenilir iç çağrılarda X-Client-IP ile iletir.
/// </summary>
public sealed class ClientIpForwardingHandler : DelegatingHandler
{
    public const string ClientIpHeaderName = "X-Client-IP";
    private readonly IHttpContextAccessor _httpContextAccessor;

    public ClientIpForwardingHandler(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var ip = _httpContextAccessor.HttpContext?.Connection.RemoteIpAddress;
        if (ip != null)
        {
            var text = ip.ToString();
            if (!string.IsNullOrEmpty(text))
                request.Headers.TryAddWithoutValidation(ClientIpHeaderName, text);
        }

        return base.SendAsync(request, cancellationToken);
    }
}
