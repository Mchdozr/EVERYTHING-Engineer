using EstokDemo.Blazor.Services.Bff;

namespace EstokDemo.Blazor.Services;

/// <summary>
/// Blazor circuit başına tek seferlik oturum hazırlığı (süresi dolan access token'ın yenilenmesi).
/// MainLayout ilk render'da tamamlanır; sayfalar API çağırmadan önce bekler.
/// </summary>
public sealed class CircuitAuthGate
{
    private readonly AuthService _authService;
    private readonly BffTokenService _tokens;
    private Task? _readyTask;
    private readonly object _lock = new();

    public CircuitAuthGate(AuthService authService, BffTokenService tokens)
    {
        _authService = authService;
        _tokens = tokens;
    }

    public bool IsReady => _readyTask is { IsCompletedSuccessfully: true }
        && _tokens.Current != null;

    public Task EnsureReadyAsync()
    {
        lock (_lock)
        {
            _readyTask ??= _authService.InitializeAsync();
            return _readyTask;
        }
    }
}
