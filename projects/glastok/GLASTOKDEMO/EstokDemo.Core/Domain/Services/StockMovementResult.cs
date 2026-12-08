namespace EstokDemo.Core.Domain.Services;

/// <summary>
/// Stok hareketi işlem sonucu - Result Pattern
/// </summary>
public class StockMovementResult
{
    public bool Success { get; private set; }
    public string? ErrorMessage { get; private set; }
    public int? StockMovementId { get; private set; }

    private StockMovementResult(bool success, string? errorMessage = null, int? stockMovementId = null)
    {
        Success = success;
        ErrorMessage = errorMessage;
        StockMovementId = stockMovementId;
    }

    public static StockMovementResult CreateSuccess(int stockMovementId)
    {
        return new StockMovementResult(true, null, stockMovementId);
    }

    public static StockMovementResult CreateFailure(string errorMessage)
    {
        return new StockMovementResult(false, errorMessage);
    }
}

