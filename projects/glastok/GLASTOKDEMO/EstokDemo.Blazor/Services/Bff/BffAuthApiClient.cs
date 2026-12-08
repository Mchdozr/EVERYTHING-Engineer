using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EstokDemo.Shared.DTOs;

namespace EstokDemo.Blazor.Services.Bff;

/// <summary>
/// GÜV-13: sunucu tarafı oturumun API çağrıları (yenileme, çıkış). Token'lar açıkça verilir; devreye
/// (circuit) ve AuthorizationMessageHandler'a bağlı değildir, indirme uç noktası gibi düz HTTP
/// isteklerinden de çağrılır.
/// </summary>
public class BffAuthApiClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<BffAuthApiClient> _logger;

    public BffAuthApiClient(HttpClient httpClient, ILogger<BffAuthApiClient> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    /// <summary>
    /// Refresh token ile yeni token çifti. <c>SessionInvalid</c>: API 400/401/403 ile reddetti (oturum
    /// ölü, çıkış gerekir); false ise ağ/5xx/429 gibi geçici hata.
    /// </summary>
    public virtual async Task<(LoginResponse? Response, bool SessionInvalid)> RefreshAsync(string refreshToken)
    {
        if (string.IsNullOrEmpty(refreshToken))
            return (null, true);

        // İptal belirteci bilerek yok: API token'ı döndürdükten sonra yanıt yarıda bırakılırsa yeni token
        // kaybolur, eldeki eski token bir sonraki denemede "yeniden kullanım" sayılıp kullanıcının tüm
        // oturumları kapanır. Üst sınır HttpClient zaman aşımıdır.
        try
        {
            using var response = await _httpClient.PostAsJsonAsync("/api/auth/refresh", new { RefreshToken = refreshToken });
            if (response.IsSuccessStatusCode)
                return (await response.Content.ReadFromJsonAsync<LoginResponse>(), false);

            var code = (int)response.StatusCode;
            return (null, code is 400 or 401 or 403);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            _logger.LogWarning(ex, "Oturum yenileme isteği başarısız (geçici)");
            return (null, false);
        }
    }

    /// <summary>Bu oturumun refresh token'ını API'de iptal eder (GÜV-15).</summary>
    public virtual async Task LogoutAsync(string accessToken, string refreshToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout")
        {
            Content = JsonContent.Create(new { RefreshToken = refreshToken })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await _httpClient.SendAsync(request);
        response.EnsureSuccessStatusCode();
    }
}
