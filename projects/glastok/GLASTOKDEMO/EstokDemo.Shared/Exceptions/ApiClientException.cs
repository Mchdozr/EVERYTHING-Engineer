namespace EstokDemo.Shared.Exceptions;

/// <summary>
/// Exception thrown when API client operations fail.
/// </summary>
public class ApiClientException : Exception
{
    /// <summary>
    /// HTTP status code from the response, if available.
    /// </summary>
    public int? StatusCode { get; }

    /// <summary>
    /// API endpoint that was called when the error occurred.
    /// </summary>
    public string? Endpoint { get; }

    public ApiClientException(string message) : base(message) { }

    public ApiClientException(string message, Exception inner)
        : base(message, inner) { }

    public ApiClientException(string message, int statusCode, string endpoint)
        : base(message)
    {
        StatusCode = statusCode;
        Endpoint = endpoint;
    }

    public ApiClientException(string message, int statusCode, string endpoint, Exception inner)
        : base(message, inner)
    {
        StatusCode = statusCode;
        Endpoint = endpoint;
    }
}
