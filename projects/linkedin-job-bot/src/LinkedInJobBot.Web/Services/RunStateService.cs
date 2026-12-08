namespace LinkedInJobBot.Web.Services;

public sealed class RunStateService
{
    private readonly object _lock = new();
    public bool IsRunning { get; private set; }
    public string? LastMessage { get; private set; }
    public DateTime? LastRunAt { get; private set; }

    public void SetRunning(bool running, string? message = null)
    {
        lock (_lock)
        {
            IsRunning = running;
            if (message is not null)
            {
                LastMessage = message;
            }

            if (!running)
            {
                LastRunAt = DateTime.Now;
            }
        }
    }
}
