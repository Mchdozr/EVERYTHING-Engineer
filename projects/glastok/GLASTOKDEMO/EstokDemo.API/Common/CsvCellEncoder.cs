namespace EstokDemo.API.Common;

public static class CsvCellEncoder
{
    public static string Encode(string? value)
    {
        var safe = value ?? string.Empty;
        if (safe.Length > 0 && safe[0] is '=' or '+' or '-' or '@' or '\t' or '\r' or '\n')
            safe = "'" + safe;

        return $"\"{safe.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }
}
