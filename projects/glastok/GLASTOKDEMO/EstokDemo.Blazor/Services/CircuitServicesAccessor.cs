using Microsoft.AspNetCore.Components.Server.Circuits;

namespace EstokDemo.Blazor.Services;

/// <summary>
/// Exposes the active Blazor circuit's IServiceProvider to non-Blazor scopes
/// (e.g. DelegatingHandlers from IHttpClientFactory). Without this, code running
/// from those scopes cannot access circuit-scoped services like BffTokenService
/// (which server-side session the circuit belongs to) — every resolution would
/// create a brand-new scope without a session.
///
/// Pattern from the official Blazor docs ("Access server-side Blazor services
/// from a different DI scope"): the accessor stores the IServiceProvider in an
/// AsyncLocal during inbound circuit activity (set by ServicesAccessorCircuitHandler).
/// </summary>
public sealed class CircuitServicesAccessor
{
    private static readonly AsyncLocal<IServiceProvider?> BlazorServices = new();

    public IServiceProvider? Services
    {
        get => BlazorServices.Value;
        set => BlazorServices.Value = value;
    }
}

/// <summary>
/// Sets <see cref="CircuitServicesAccessor.Services"/> on every inbound circuit
/// activity (component init, event, render) so handlers running on the
/// circuit's async flow can resolve services from the circuit's scope.
/// </summary>
public sealed class ServicesAccessorCircuitHandler : CircuitHandler
{
    private readonly IServiceProvider _services;
    private readonly CircuitServicesAccessor _servicesAccessor;

    public ServicesAccessorCircuitHandler(
        IServiceProvider services,
        CircuitServicesAccessor servicesAccessor)
    {
        _services = services;
        _servicesAccessor = servicesAccessor;
    }

    public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(
        Func<CircuitInboundActivityContext, Task> next) =>
            async context =>
            {
                _servicesAccessor.Services = _services;
                try
                {
                    await next(context);
                }
                finally
                {
                    _servicesAccessor.Services = null;
                }
            };
}
