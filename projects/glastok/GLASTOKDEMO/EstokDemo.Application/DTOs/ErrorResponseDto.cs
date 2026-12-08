namespace EstokDemo.Application.DTOs;

/// <summary>
/// Standardized error response format for API errors
/// </summary>
public class ErrorResponseDto
{
    /// <summary>
    /// Error code for programmatic handling (e.g., "VALIDATION_ERROR", "NOT_FOUND")
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// Human-readable error message
    /// </summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>
    /// Optional details about the error
    /// </summary>
    public string? Details { get; set; }

    /// <summary>
    /// Optional correlation ID for tracking
    /// </summary>
    public string? TraceId { get; set; }

    public static ErrorResponseDto Create(string code, string message, string? details = null)
    {
        return new ErrorResponseDto
        {
            Code = code,
            Message = message,
            Details = details
        };
    }

    public static ErrorResponseDto ValidationError(string message, string? details = null)
        => Create("VALIDATION_ERROR", message, details);

    public static ErrorResponseDto NotFound(string message)
        => Create("NOT_FOUND", message);

    public static ErrorResponseDto Conflict(string message)
        => Create("CONFLICT", message);

    public static ErrorResponseDto InternalError(string message, string? details = null)
        => Create("INTERNAL_ERROR", message, details);

    public static ErrorResponseDto Unauthorized(string message = "Yetkilendirme gerekli")
        => Create("UNAUTHORIZED", message);

    public static ErrorResponseDto Forbidden(string message = "Bu işlem için yetkiniz yok")
        => Create("FORBIDDEN", message);
}
