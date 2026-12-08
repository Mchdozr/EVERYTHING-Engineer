namespace EstokDemo.Blazor.Services;

/// <summary>
/// Circuit başına tek seferlik auth + izin hazırlığı (paralel OnAfterRender patlamasını önler).
/// </summary>
public sealed class CircuitBootstrap
{
    private readonly CircuitAuthGate _circuitAuthGate;
    private readonly PermissionService _permissionService;
    private Task? _readyTask;
    private readonly object _lock = new();

    public CircuitBootstrap(CircuitAuthGate circuitAuthGate, PermissionService permissionService)
    {
        _circuitAuthGate = circuitAuthGate;
        _permissionService = permissionService;
    }

    public Task EnsureAppReadyAsync()
    {
        lock (_lock)
        {
            _readyTask ??= RunAsync();
            return _readyTask;
        }
    }

    private async Task RunAsync()
    {
        await _circuitAuthGate.EnsureReadyAsync();
        await _permissionService.InitializeAsync();
    }
}
