using System.Net;
using System.Text.Json;

namespace EstokDemo.Shared.Services;

/// <summary>
/// API'nin hata yanıtı. <see cref="Exception.Message"/> kullanıcıya gösterilebilir metindir (API'nin
/// kendi mesajı veya duruma göre Türkçe açıklama). HTTP yanıtı alındığı için ağ hatası değildir.
/// </summary>
public sealed class ApiException : HttpRequestException
{
    public ApiException(string message, HttpStatusCode statusCode)
        : base(message, null, statusCode)
    {
    }
}

/// <summary>
/// UI-07: <c>EnsureSuccessStatusCode()</c> API'nin gövdedeki mesajını (ör. "Yetersiz stok") atıyor,
/// arayüz de her HTTP hatasını "Sunucuya ulaşılamadı" gösteriyordu. Hata gövdesi burada çözülür.
/// </summary>
public static class ApiErrors
{
    private const int MaxPlainTextLength = 300;

    public static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken = default)
    {
        if (!response.IsSuccessStatusCode)
            throw await CreateAsync(response, cancellationToken: cancellationToken);
    }

    public static async Task<ApiException> CreateAsync(
        HttpResponseMessage response,
        string? prefix = null,
        CancellationToken cancellationToken = default)
    {
        var message = await ReadMessageAsync(response, cancellationToken) ?? DefaultMessage(response.StatusCode);
        return new ApiException(string.IsNullOrEmpty(prefix) ? message : $"{prefix}: {message}", response.StatusCode);
    }

    /// <summary>
    /// Desteklenen gövdeler: middleware <c>{"statusCode","message"}</c>, <c>ErrorResponseDto</c>,
    /// ModelState / ProblemDetails (<c>errors</c>, <c>detail</c>, <c>title</c>), JSON string ve düz metin.
    /// </summary>
    public static async Task<string?> ReadMessageAsync(HttpResponseMessage response, CancellationToken cancellationToken = default)
    {
        string body;
        try
        {
            body = (await response.Content.ReadAsStringAsync(cancellationToken)).Trim();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }

        if (body.Length == 0 || body.StartsWith('<'))
            return null;

        if (body.StartsWith('{'))
            return ReadJsonMessage(body);

        if (body.StartsWith('"'))
        {
            try
            {
                return Clean(JsonSerializer.Deserialize<string>(body));
            }
            catch (JsonException)
            {
                return null;
            }
        }

        return body.Length <= MaxPlainTextLength ? body : null;
    }

    public static string DefaultMessage(HttpStatusCode statusCode) => statusCode switch
    {
        HttpStatusCode.BadRequest => "İstek geçersiz. Girdiğiniz bilgileri kontrol edin.",
        HttpStatusCode.Unauthorized => "Oturumunuzun süresi doldu. Lütfen tekrar giriş yapın.",
        HttpStatusCode.Forbidden => "Bu işlem için yetkiniz yok.",
        HttpStatusCode.NotFound => "Kayıt bulunamadı.",
        HttpStatusCode.Conflict => "Kayıt aynı anda başka bir işlemle değiştirildi. Sayfayı yenileyip tekrar deneyin.",
        HttpStatusCode.RequestEntityTooLarge => "Gönderilen veri çok büyük.",
        HttpStatusCode.TooManyRequests => "Çok fazla istek gönderildi. Lütfen biraz bekleyip tekrar deneyin.",
        _ when (int)statusCode >= 500 => "Sunucuda bir hata oluştu. Lütfen daha sonra tekrar deneyin.",
        _ => $"İstek başarısız oldu (HTTP {(int)statusCode})."
    };

    private static string? ReadJsonMessage(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return null;

            if (TryGetString(root, "message", out var message))
                return message;

            // ModelState doğrulama hataları: { "errors": { "Name": ["..."] } } — ilk hata yeterli.
            if (TryGetProperty(root, "errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
            {
                foreach (var field in errors.EnumerateObject())
                {
                    if (field.Value.ValueKind != JsonValueKind.Array)
                        continue;
                    foreach (var item in field.Value.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.String && Clean(item.GetString()) is { } error)
                            return error;
                    }
                }
            }

            if (TryGetString(root, "detail", out var detail))
                return detail;
            return TryGetString(root, "title", out var title) ? title : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool TryGetString(JsonElement element, string name, out string? value)
    {
        value = TryGetProperty(element, name, out var property) && property.ValueKind == JsonValueKind.String
            ? Clean(property.GetString())
            : null;
        return value != null;
    }

    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    private static string? Clean(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }
}
