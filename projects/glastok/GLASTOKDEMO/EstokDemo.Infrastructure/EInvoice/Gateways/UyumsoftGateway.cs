using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EstokDemo.Core.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace EstokDemo.Infrastructure.EInvoice.Gateways;

public class UyumsoftGateway : IEInvoiceGateway
{
    private readonly HttpClient _httpClient;
    private readonly GatewayCredentials _credentials;
    private readonly ILogger<UyumsoftGateway> _logger;
    private readonly IConfiguration _configuration;

    public UyumsoftGateway(
        HttpClient httpClient,
        GatewayCredentials credentials,
        IConfiguration configuration,
        ILogger<UyumsoftGateway> logger)
    {
        _httpClient = httpClient;
        _credentials = credentials;
        _configuration = configuration;
        _logger = logger;

        var baseUrl = credentials.BaseUrl ?? configuration["EInvoice:Uyumsoft:BaseUrl"];
        if (!string.IsNullOrWhiteSpace(baseUrl))
        {
            _httpClient.BaseAddress = new Uri(baseUrl);
        }

        if (!string.IsNullOrWhiteSpace(credentials.ApiKey))
        {
            _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("X-Api-Key", credentials.ApiKey);
        }

        if (!string.IsNullOrWhiteSpace(credentials.Username) && !string.IsNullOrWhiteSpace(credentials.Password))
        {
            var raw = $"{credentials.Username}:{credentials.Password}";
            var base64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(raw));
            _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", base64);
        }
    }

    public async Task<SendResult> SendInvoiceAsync(EInvoiceEnvelope envelope, CancellationToken ct)
    {
        try
        {
            var path = _configuration["EInvoice:Uyumsoft:Endpoints:SendInvoice"] ?? "/api/einvoice/send";
            var payload = new
            {
                invoiceUuid = envelope.InvoiceUuid,
                invoiceNumber = envelope.InvoiceNumber,
                scenario = envelope.Scenario,
                documentType = envelope.DocumentType,
                ublXml = envelope.UblXml,
                senderTaxNumber = envelope.SenderTaxNumber,
                senderAlias = envelope.SenderAlias,
                receiverTaxNumber = envelope.ReceiverTaxNumber,
                receiverAlias = envelope.ReceiverAlias,
                idempotencyKey = envelope.IdempotencyKey
            };

            using var response = await _httpClient.PostAsJsonAsync(path, payload, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                return new SendResult(false, null, ((int)response.StatusCode).ToString(), body);
            }

            using var json = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
            var root = json.RootElement;
            var envelopeId = ReadString(root, "envelopeId") ?? ReadString(root, "id");
            var success = ReadBool(root, "success") || ReadBool(root, "isSuccess") || !string.IsNullOrWhiteSpace(envelopeId);
            var errorCode = ReadString(root, "errorCode");
            var errorMessage = ReadString(root, "errorMessage") ?? ReadString(root, "message");

            if (!success && string.IsNullOrWhiteSpace(errorMessage))
            {
                errorMessage = "Uyumsoft send response başarısız döndü.";
            }

            return new SendResult(success, envelopeId, errorCode, errorMessage);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Uyumsoft gönderim hatası. UUID={InvoiceUuid}", envelope.InvoiceUuid);
            return new SendResult(false, null, "UYUMSOFT_SEND_EXCEPTION", ex.Message);
        }
    }

    public async Task<StatusResult> GetStatusAsync(string envelopeId, CancellationToken ct)
    {
        try
        {
            var pathTemplate = _configuration["EInvoice:Uyumsoft:Endpoints:GetStatus"] ?? "/api/einvoice/status/{envelopeId}";
            var path = pathTemplate.Replace("{envelopeId}", Uri.EscapeDataString(envelopeId));
            using var response = await _httpClient.GetAsync(path, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                return new StatusResult(false, "Unknown", ((int)response.StatusCode).ToString(), body, null);
            }

            using var json = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
            var root = json.RootElement;
            var success = ReadBool(root, "success") || ReadBool(root, "isSuccess") || response.IsSuccessStatusCode;
            var rawStatus = ReadString(root, "status") ?? ReadString(root, "state") ?? "Pending";
            var normalized = NormalizeStatus(rawStatus);
            var code = ReadString(root, "gibResponseCode") ?? ReadString(root, "responseCode");
            var message = ReadString(root, "gibResponseMessage") ?? ReadString(root, "message");

            return new StatusResult(success, normalized, code, message, DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Uyumsoft status sorgu hatası. EnvelopeId={EnvelopeId}", envelopeId);
            return new StatusResult(false, "Unknown", "UYUMSOFT_STATUS_EXCEPTION", ex.Message, null);
        }
    }

    public async Task<CancelResult> CancelInvoiceAsync(string invoiceUuid, string reason, CancellationToken ct)
    {
        try
        {
            var path = _configuration["EInvoice:Uyumsoft:Endpoints:CancelInvoice"] ?? "/api/einvoice/cancel";
            var payload = new { invoiceUuid, reason };
            using var response = await _httpClient.PostAsJsonAsync(path, payload, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                return new CancelResult(false, ((int)response.StatusCode).ToString(), body);
            }

            using var json = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
            var root = json.RootElement;
            var success = ReadBool(root, "success") || ReadBool(root, "isSuccess") || response.IsSuccessStatusCode;
            var errorCode = ReadString(root, "errorCode");
            var errorMessage = ReadString(root, "errorMessage") ?? ReadString(root, "message");

            return new CancelResult(success, errorCode, success ? null : errorMessage);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Uyumsoft iptal hatası. InvoiceUuid={InvoiceUuid}", invoiceUuid);
            return new CancelResult(false, "UYUMSOFT_CANCEL_EXCEPTION", ex.Message);
        }
    }

    public async Task<PayerCheckResult> IsEInvoicePayerAsync(string taxNumber, CancellationToken ct)
    {
        try
        {
            var pathTemplate = _configuration["EInvoice:Uyumsoft:Endpoints:IsPayer"] ?? "/api/einvoice/payer-check?taxNumber={taxNumber}";
            var path = pathTemplate.Replace("{taxNumber}", Uri.EscapeDataString(taxNumber));
            using var response = await _httpClient.GetAsync(path, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                return new PayerCheckResult(false, null, null, DateTime.UtcNow);
            }

            using var json = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
            var root = json.RootElement;
            var isRegistered = ReadBool(root, "isRegistered") || ReadBool(root, "isEInvoicePayer");
            var alias = ReadString(root, "alias");
            var title = ReadString(root, "title") ?? ReadString(root, "companyTitle");

            return new PayerCheckResult(isRegistered, alias, title, DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Uyumsoft mükellef sorgu hatası. TaxNumber={TaxNumber}", taxNumber);
            return new PayerCheckResult(false, null, null, DateTime.UtcNow);
        }
    }

    public async Task<ConnectionTestResult> TestConnectionAsync(CancellationToken ct)
    {
        try
        {
            var path = _configuration["EInvoice:Uyumsoft:Endpoints:ConnectionTest"] ?? "/api/einvoice/connection-test";
            using var response = await _httpClient.GetAsync(path, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                return new ConnectionTestResult(false, $"Uyumsoft bağlantı hatası: {(int)response.StatusCode}", null);
            }

            using var json = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
            var root = json.RootElement;
            var success = ReadBool(root, "success") || ReadBool(root, "isSuccess") || response.IsSuccessStatusCode;
            var message = ReadString(root, "message") ?? "Uyumsoft bağlantısı başarılı";
            var version = ReadString(root, "version") ?? ReadString(root, "integratorVersion");

            return new ConnectionTestResult(success, message, version);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Uyumsoft bağlantı testi hatası.");
            return new ConnectionTestResult(false, $"Uyumsoft bağlantı testi başarısız: {ex.Message}", null);
        }
    }

    private static string NormalizeStatus(string rawStatus)
    {
        var normalized = rawStatus.Trim().ToUpperInvariant();
        return normalized switch
        {
            "ACCEPTED" or "KABUL" or "OK" => "Accepted",
            "REJECTED" or "RED" => "Rejected",
            _ => "Pending"
        };
    }

    private static bool ReadBool(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var value))
        {
            return false;
        }

        if (value.ValueKind == JsonValueKind.True) return true;
        if (value.ValueKind == JsonValueKind.False) return false;
        if (value.ValueKind == JsonValueKind.String && bool.TryParse(value.GetString(), out var parsed))
        {
            return parsed;
        }

        return false;
    }

    private static string? ReadString(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.ToString(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null
        };
    }
}
