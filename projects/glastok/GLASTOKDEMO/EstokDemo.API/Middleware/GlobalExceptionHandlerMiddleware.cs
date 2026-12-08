using System.Net;
using System.Text.Json;
using EstokDemo.Core.Exceptions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.API.Middleware;

public class GlobalExceptionHandlerMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionHandlerMiddleware> _logger;

    public GlobalExceptionHandlerMiddleware(
        RequestDelegate next,
        ILogger<GlobalExceptionHandlerMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            if (context.Response.HasStarted)
            {
                if (ex is OperationCanceledException && context.RequestAborted.IsCancellationRequested)
                    _logger.LogDebug(ex, "İstek response başladıktan sonra iptal edildi");
                else
                    _logger.LogError(ex, "Response başladıktan sonra işlenemeyen hata oluştu");

                context.Abort();
                return;
            }

            await HandleExceptionAsync(context, ex);
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        context.Response.ContentType = "application/json";
        var response = context.Response;

        var errorResponse = new ErrorResponse
        {
            StatusCode = (int)HttpStatusCode.InternalServerError,
            Message = "Bir hata oluştu."
        };

        switch (exception)
        {
            // Client istemcisi requesti iptal etti — 5xx olarak loglamak SLO grafiklerinde
            // sahte alarmlara sebep oluyordu. Sessizce 499 (client closed request) dön.
            case OperationCanceledException when context.RequestAborted.IsCancellationRequested:
                response.StatusCode = 499;
                _logger.LogDebug(exception, "İstek iptal edildi (client disconnected)");
                return;

            case ValidationException validationEx:
                response.StatusCode = (int)HttpStatusCode.BadRequest;
                errorResponse.StatusCode = (int)HttpStatusCode.BadRequest;
                errorResponse.Message = validationEx.Message;
                _logger.LogWarning(validationEx, "Validasyon hatası");
                break;

            case NotFoundException notFoundEx:
                response.StatusCode = (int)HttpStatusCode.NotFound;
                errorResponse.StatusCode = (int)HttpStatusCode.NotFound;
                errorResponse.Message = notFoundEx.Message;
                _logger.LogWarning(notFoundEx, "Varlık bulunamadı");
                break;

            case InvalidOperationException invalidOpEx:
                response.StatusCode = (int)HttpStatusCode.BadRequest;
                errorResponse.StatusCode = (int)HttpStatusCode.BadRequest;
                // Sadece uygulama kodumuzdan gelen mesajlari kullaniciya goster.
                // EF Core / framework istisnalari icteki tablo/kolon adlarini sizdirabilir.
                errorResponse.Message = IsApplicationException(invalidOpEx)
                    ? invalidOpEx.Message
                    : "Gecersiz islem.";
                _logger.LogWarning(invalidOpEx, "Geçersiz işlem");
                break;

            case ArgumentException argEx:
                response.StatusCode = (int)HttpStatusCode.BadRequest;
                errorResponse.StatusCode = (int)HttpStatusCode.BadRequest;
                errorResponse.Message = IsApplicationException(argEx)
                    ? argEx.Message
                    : "Gecersiz argüman.";
                _logger.LogWarning(argEx, "Geçersiz argüman");
                break;

            case UnauthorizedAccessException:
                response.StatusCode = (int)HttpStatusCode.Unauthorized;
                errorResponse.StatusCode = (int)HttpStatusCode.Unauthorized;
                errorResponse.Message = "Yetkisiz erişim.";
                _logger.LogWarning(exception, "Yetkisiz erişim denemesi");
                break;

            // EŞZ-02 / EŞZ-03: controller'lar artık DbUpdateException'ı yutmuyor (önceden 500 dönüyordu);
            // çift tıklama, aynı anda onay/iptal/kes ve paralel aynı adlı kayıt burada 409 olur.
            case DbUpdateConcurrencyException concurrencyEx:
                response.StatusCode = (int)HttpStatusCode.Conflict;
                errorResponse.StatusCode = (int)HttpStatusCode.Conflict;
                errorResponse.Message = "Kayıt aynı anda başka bir işlemle değiştirildi. Sayfayı yenileyip tekrar deneyin.";
                _logger.LogWarning(concurrencyEx, "Eşzamanlılık çakışması");
                break;

            case DbUpdateException dbEx:
                response.StatusCode = (int)HttpStatusCode.Conflict;
                errorResponse.StatusCode = (int)HttpStatusCode.Conflict;
                errorResponse.Message = FindSqlErrorNumber(dbEx) switch
                {
                    2601 or 2627 => "Aynı bilgilere sahip bir kayıt zaten var (ad, kod veya numara benzersiz olmalı).",
                    547 => "Kayıt başka kayıtlarla ilişkili olduğu için işlem yapılamadı.",
                    1205 => "İşlem aynı anda yapılan başka bir işlemle çakıştı. Tekrar deneyin.",
                    _ => "Veritabanı güncelleme hatası."
                };
                _logger.LogWarning(dbEx, "Veritabanı güncelleme çakışması");
                break;

            case HttpRequestException httpEx:
                response.StatusCode = (int)HttpStatusCode.BadGateway;
                errorResponse.StatusCode = (int)HttpStatusCode.BadGateway;
                errorResponse.Message = "Harici servis hatası.";
                _logger.LogError(httpEx, "Harici servis hatası");
                break;

            // Kestrel/MVC gövde okuma hataları (1 MB sınırını aşan gövde → 413, bozuk istek → 400).
            // Kendi durum kodunu taşır; default dala düşüp 500 olarak raporlanmamalı.
            case BadHttpRequestException badRequestEx:
                response.StatusCode = badRequestEx.StatusCode;
                errorResponse.StatusCode = badRequestEx.StatusCode;
                errorResponse.Message = badRequestEx.StatusCode == StatusCodes.Status413PayloadTooLarge
                    ? "İstek boyutu izin verilen sınırı aşıyor."
                    : "Geçersiz istek.";
                _logger.LogWarning(badRequestEx, "Geçersiz HTTP isteği");
                break;

            default:
                // GÜV-08: durum kodu atanmazsa yanıt 200 gider ve istemci hatayı başarı sanar.
                response.StatusCode = (int)HttpStatusCode.InternalServerError;
                // Security: Never expose internal exception details to clients
                errorResponse.Message = "Bir hata oluştu. Lütfen daha sonra tekrar deneyin.";
                _logger.LogError(exception, "Beklenmeyen hata: {Message}", exception.Message);
                break;
        }

        var jsonResponse = JsonSerializer.Serialize(errorResponse, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        await response.WriteAsync(jsonResponse);
    }

    private static int? FindSqlErrorNumber(Exception ex)
    {
        for (var current = ex; current != null; current = current.InnerException)
        {
            if (current is SqlException sqlException)
                return sqlException.Number;
        }

        return null;
    }

    private static bool IsApplicationException(Exception ex)
    {
        // Stack trace tepe assembly EstokDemo.* ise uygulama icinde firlatilmis demektir.
        // EF Core / Microsoft.* / System.* istisnalari icin mesaj sanitize edilir.
        var sourceAssembly = ex.TargetSite?.DeclaringType?.Assembly?.GetName().Name;
        if (string.IsNullOrEmpty(sourceAssembly)) return false;
        return sourceAssembly.StartsWith("EstokDemo.", StringComparison.Ordinal);
    }

    private class ErrorResponse
    {
        public int StatusCode { get; set; }
        public string Message { get; set; } = string.Empty;
    }
}

