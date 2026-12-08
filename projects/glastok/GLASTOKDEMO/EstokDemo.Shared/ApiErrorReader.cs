using System.Text;
using System.Text.Json;

namespace EstokDemo.Shared;

public static class ApiErrorReader
{
    public static string ReadMessage(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
            return string.Empty;

        var trimmed = body.Trim();

        if (trimmed.StartsWith('{'))
        {
            try
            {
                using var doc = JsonDocument.Parse(trimmed);
                var root = doc.RootElement;

                if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
                {
                    var fromErrors = ReadValidationErrors(errors);
                    if (!string.IsNullOrWhiteSpace(fromErrors))
                        return fromErrors;
                }

                if (root.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String)
                    return detail.GetString() ?? trimmed;
                if (root.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String)
                {
                    var titleText = title.GetString();
                    if (!string.IsNullOrWhiteSpace(titleText)
                        && !titleText.Contains("validation errors", StringComparison.OrdinalIgnoreCase))
                        return titleText;
                }
                if (root.TryGetProperty("message", out var message) && message.ValueKind == JsonValueKind.String)
                    return message.GetString() ?? trimmed;
            }
            catch (JsonException)
            {
                // düz metin / tırnaklı JSON string
            }
        }

        if (trimmed.StartsWith('"') && trimmed.EndsWith('"'))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<string>(trimmed);
                if (!string.IsNullOrWhiteSpace(parsed))
                    return parsed;
            }
            catch (JsonException)
            {
                // ignore
            }
        }

        return trimmed;
    }

    private static string ReadValidationErrors(JsonElement errors)
    {
        var messages = new List<string>();
        foreach (var field in errors.EnumerateObject())
        {
            if (field.Value.ValueKind != JsonValueKind.Array)
                continue;
            foreach (var item in field.Value.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String)
                {
                    var text = item.GetString();
                    if (!string.IsNullOrWhiteSpace(text))
                        messages.Add(text);
                }
            }
        }

        return messages.Count == 0
            ? string.Empty
            : string.Join(" ", messages.Distinct(StringComparer.Ordinal));
    }
}
