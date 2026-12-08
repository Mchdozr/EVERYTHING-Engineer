using System;
using System.Collections.Generic;

namespace EstokDemo.Blazor.Components.Shared;

/// <summary>
/// Central toast queue. Components call <c>Show</c>/<c>Success</c>/<c>Error</c>
/// from anywhere and a single <c>ToastHost</c> renders the visual queue.
/// </summary>
/// <remarks>
/// REGISTRATION: in Program.cs add: builder.Services.AddScoped&lt;ToastService&gt;();
/// MOUNTING:    in MainLayout.razor add &lt;ToastHost /&gt; just before the closing &lt;/main&gt; tag.
/// (Phase 2D wires this up — do not register here.)
/// </remarks>
public class ToastService
{
    /// <summary>
    /// Fires whenever the toast queue changes (added, dismissed, cleared).
    /// <c>ToastHost</c> subscribes to re-render.
    /// </summary>
    public event Action? OnChange;

    private readonly List<ToastMessage> _toasts = new();

    /// <summary>Read-only snapshot of current toasts in display order.</summary>
    public IReadOnlyList<ToastMessage> Toasts => _toasts;

    /// <summary>
    /// Show a toast. Variant is one of: <c>info</c>, <c>success</c>, <c>warning</c>, <c>danger</c>.
    /// </summary>
    /// <param name="message">Body text shown in the toast.</param>
    /// <param name="variant">Visual variant. Defaults to <c>info</c>.</param>
    /// <param name="autoDismissMs">Auto-dismiss timeout. Pass 0 to require manual dismissal.</param>
    public void Show(string message, string variant = "info", int autoDismissMs = 4000)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        var toast = new ToastMessage(Guid.NewGuid(), message, NormalizeVariant(variant), autoDismissMs);
        _toasts.Add(toast);
        OnChange?.Invoke();
    }

    /// <summary>Convenience: show a success toast.</summary>
    public void Success(string message) => Show(message, "success");

    /// <summary>Convenience: show a danger/error toast.</summary>
    public void Error(string message) => Show(message, "danger");

    /// <summary>Convenience: show a warning toast.</summary>
    public void Warning(string message) => Show(message, "warning");

    /// <summary>Convenience: show an info toast.</summary>
    public void Info(string message) => Show(message, "info");

    /// <summary>Dismiss a toast by id. Safe to call for unknown ids.</summary>
    public void Dismiss(Guid id)
    {
        var removed = _toasts.RemoveAll(t => t.Id == id);
        if (removed > 0)
        {
            OnChange?.Invoke();
        }
    }

    /// <summary>Clear every toast in the queue.</summary>
    public void Clear()
    {
        if (_toasts.Count == 0)
        {
            return;
        }

        _toasts.Clear();
        OnChange?.Invoke();
    }

    private static string NormalizeVariant(string variant) => variant switch
    {
        "success" or "info" or "warning" or "danger" => variant,
        _ => "info",
    };
}

/// <summary>
/// Immutable toast payload tracked by <see cref="ToastService"/>.
/// </summary>
/// <param name="Id">Stable id used by <c>ToastHost</c> for keyed rendering and dismissal.</param>
/// <param name="Message">Body text.</param>
/// <param name="Variant">One of <c>info</c>, <c>success</c>, <c>warning</c>, <c>danger</c>.</param>
/// <param name="AutoDismissMs">Auto-dismiss timeout in milliseconds. 0 = manual only.</param>
public record ToastMessage(Guid Id, string Message, string Variant, int AutoDismissMs);
