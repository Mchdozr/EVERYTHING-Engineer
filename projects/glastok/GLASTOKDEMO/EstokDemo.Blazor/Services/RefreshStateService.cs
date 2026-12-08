namespace EstokDemo.Blazor.Services;

/// <summary>
/// Eş zamanlı 401'lerde sadece tek bir refresh isteği yapılmasını garanti eder.
/// Scoped lifetime ile bir Blazor circuit ömrü boyunca tek instance paylaşılır.
///
/// Tasarım: Caller'lar semaphore altında aktif task'ın referansını okur/oluşturur,
/// sonra semaphore'u bırakıp task'ı await eder. Böylece eş zamanlı caller'lar
/// aynı task'ı paylaşır. Cleanup (slot serbest bırakma) işi başlatan caller yapar.
/// </summary>
public class RefreshStateService
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);
    private Task<TokenRefreshOutcome>? _activeRefresh;

    /// <summary>
    /// Aynı anda gelen 401'ler aynı refresh task'ını paylaşır.
    /// İlk çağıran refresh işlemini başlatır ve cleanup'tan sorumludur,
    /// diğerleri sadece sonucu bekler.
    /// </summary>
    public async Task<TokenRefreshOutcome> RefreshOnceAsync(
        Func<Task<TokenRefreshOutcome>> refreshFunc)
    {
        Task<TokenRefreshOutcome> taskToAwait;
        bool isInitiator;

        await _semaphore.WaitAsync();
        try
        {
            if (_activeRefresh == null)
            {
                _activeRefresh = Task.Run(refreshFunc);
                isInitiator = true;
            }
            else
            {
                isInitiator = false;
            }
            taskToAwait = _activeRefresh;
        }
        finally
        {
            _semaphore.Release();
        }

        try
        {
            return await taskToAwait;
        }
        finally
        {
            if (isInitiator)
            {
                await _semaphore.WaitAsync();
                try
                {
                    if (ReferenceEquals(_activeRefresh, taskToAwait))
                        _activeRefresh = null;
                }
                finally
                {
                    _semaphore.Release();
                }
            }
        }
    }
}
