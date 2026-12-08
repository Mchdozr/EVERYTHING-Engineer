using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;

namespace EstokDemo.Core.Domain.Services;

/// <summary>
/// Stok yönetimi domain service implementation
/// </summary>
public class InventoryService : IInventoryService
{
    private readonly IProductRepository _productRepository;
    private readonly IStockMovementRepository _stockMovementRepository;
    private readonly IWarehouseRepository _warehouseRepository;
    private readonly IUnitOfWork _unitOfWork;

    // Concurrency retry settings
    private const int MaxRetryAttempts = 3;
    private const int RetryDelayMs = 100;

    public InventoryService(
        IProductRepository productRepository,
        IStockMovementRepository stockMovementRepository,
        IWarehouseRepository warehouseRepository,
        IUnitOfWork unitOfWork)
    {
        _productRepository = productRepository;
        _stockMovementRepository = stockMovementRepository;
        _warehouseRepository = warehouseRepository;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Checks if an exception is a concurrency conflict exception. SQL Server
    /// deadlock (error 1205) is also treated as retryable; otherwise deadlocks
    /// would surface as 500 even though "retry on deadlock" is the canonical
    /// handling. Type-name check is preserved as a fallback so downstream
    /// providers without a SqlException stay covered.
    /// </summary>
    private static bool IsConcurrencyException(Exception ex)
    {
        if (ex.GetType().Name.Contains("ConcurrencyException") ||
            ex.GetType().Name.Contains("DbUpdateConcurrency") ||
            ex.InnerException?.GetType().Name.Contains("ConcurrencyException") == true)
        {
            return true;
        }

        // Microsoft.Data.SqlClient.SqlException with deadlock victim error number.
        for (var cur = ex; cur != null; cur = cur.InnerException)
        {
            if (cur.GetType().Name == "SqlException")
            {
                var numberProp = cur.GetType().GetProperty("Number");
                if (numberProp?.GetValue(cur) is int number && number == 1205)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Kilit sonrası çakışma yalnızca deadlock gibi istisnai durumlarda kalır; aynı anda yeniden
    // denemeler çarpışmasın diye bekleme rastgele kaydırılır.
    private static int RetryDelay(int attempt) => RetryDelayMs * attempt + Random.Shared.Next(0, RetryDelayMs);

    public async Task ProcessStockMovementAsync(StockMovement movement, CancellationToken cancellationToken = default)
    {
        for (int attempt = 1; attempt <= MaxRetryAttempts; attempt++)
        {
            try
            {
                await _unitOfWork.BeginTransactionAsync();
                // EŞZ-04: aynı ürüne eşzamanlı işlemler sıraya girer (çakışıp reddedilmez).
                await _productRepository.LockForStockUpdateAsync(new[] { movement.ProductId }, cancellationToken);

                var product = await _productRepository.GetByIdAsync(movement.ProductId);
                if (product == null)
                {
                    await _unitOfWork.RollbackTransactionAsync();
                    throw new InvalidOperationException($"Ürün bulunamadı: {movement.ProductId}");
                }

                if (movement.MovementType == MovementType.In)
                {
                    product.ReceiveStock(movement.WarehouseId, movement.Quantity, movement.Notes);
                }
                else if (movement.MovementType == MovementType.Out)
                {
                    // Manuel/ham çıkış: rezervasyona dokunma, yalnızca kullanılabilir stoktan düş.
                    product.IssueStock(movement.WarehouseId, movement.Quantity, movement.Notes, consumeReservation: false);
                }

                if (movement.Date == default)
                {
                    movement.Date = DateTime.UtcNow;
                }
                await _stockMovementRepository.AddAsync(movement);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                await _unitOfWork.CommitTransactionAsync();
                return;
            }
            catch (Exception ex) when (IsConcurrencyException(ex) && attempt < MaxRetryAttempts)
            {
                await _unitOfWork.RollbackTransactionAsync();
                _unitOfWork.ClearChangeTracker();
                await Task.Delay(RetryDelay(attempt), cancellationToken);
                continue;
            }
            catch (Exception ex) when (IsConcurrencyException(ex))
            {
                await _unitOfWork.RollbackTransactionAsync();
                _unitOfWork.ClearChangeTracker();
                throw new InvalidOperationException("Eşzamanlı güncelleme hatası. Lütfen tekrar deneyin.", ex);
            }
            catch (Exception)
            {
                await _unitOfWork.RollbackTransactionAsync();
                _unitOfWork.ClearChangeTracker();
                throw;
            }
        }
    }

    public async Task<StockMovementResult> ReceiveStockAsync(int productId, int warehouseId, decimal quantity, int? userId, string? notes, CancellationToken cancellationToken = default)
    {
        // Validate quantity
        if (quantity <= 0)
        {
            return StockMovementResult.CreateFailure("Miktar sıfırdan büyük olmalıdır.");
        }

        for (int attempt = 1; attempt <= MaxRetryAttempts; attempt++)
        {
            try
            {
                await _unitOfWork.BeginTransactionAsync(cancellationToken);
                // EŞZ-04: aynı ürüne eşzamanlı işlemler sıraya girer (çakışıp reddedilmez).
                await _productRepository.LockForStockUpdateAsync(new[] { productId }, cancellationToken);

                var product = await _productRepository.GetByIdAsync(productId);
                if (product == null)
                {
                    await _unitOfWork.RollbackTransactionAsync();
                    return StockMovementResult.CreateFailure("Ürün bulunamadı.");
                }

                var warehouse = await _warehouseRepository.GetByIdAsync(warehouseId);
                if (warehouse == null)
                {
                    await _unitOfWork.RollbackTransactionAsync();
                    return StockMovementResult.CreateFailure("Depo bulunamadı.");
                }

                product.ReceiveStock(warehouseId, quantity, notes);

                var movement = new StockMovement
                {
                    ProductId = productId,
                    WarehouseId = warehouseId,
                    MovementType = MovementType.In,
                    Quantity = quantity,
                    Date = DateTime.UtcNow,
                    UserId = userId,
                    Notes = notes
                };

                await _stockMovementRepository.AddAsync(movement);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                await _unitOfWork.CommitTransactionAsync(cancellationToken);

                return StockMovementResult.CreateSuccess(movement.Id);
            }
            catch (Exception ex) when (IsConcurrencyException(ex) && attempt < MaxRetryAttempts)
            {
                await _unitOfWork.RollbackTransactionAsync();
                _unitOfWork.ClearChangeTracker();
                // CANCEL-FIX: client-aborted requests must unblock the retry sleep.
                await Task.Delay(RetryDelay(attempt), cancellationToken);
                continue;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // OCE'i swallow etme — caller cancellation'i 400 BadRequest olarak gozukmesin.
                await _unitOfWork.RollbackTransactionAsync();
                _unitOfWork.ClearChangeTracker();
                if (IsConcurrencyException(ex))
                {
                    return StockMovementResult.CreateFailure("Eşzamanlı güncelleme hatası. Lütfen tekrar deneyin.");
                }
                // GUVENLIK: ex.Message SQL/EF detaylarini sizdiriyordu — sabit mesaj donduruyoruz.
                // Detayli hata caller (controller) tarafinda log'lanacak.
                return StockMovementResult.CreateFailure("Stok girişi sırasında bir hata oluştu. Lütfen tekrar deneyin.");
            }
        }

        return StockMovementResult.CreateFailure("İşlem başarısız. Maksimum deneme sayısına ulaşıldı.");
    }

    public async Task<StockMovementResult> IssueStockAsync(int productId, int warehouseId, decimal quantity, int? userId, string? notes, CancellationToken cancellationToken = default)
    {
        // Validate quantity
        if (quantity <= 0)
        {
            return StockMovementResult.CreateFailure("Miktar sıfırdan büyük olmalıdır.");
        }

        for (int attempt = 1; attempt <= MaxRetryAttempts; attempt++)
        {
            try
            {
                await _unitOfWork.BeginTransactionAsync(cancellationToken);
                // EŞZ-04: aynı ürüne eşzamanlı işlemler sıraya girer (çakışıp reddedilmez).
                await _productRepository.LockForStockUpdateAsync(new[] { productId }, cancellationToken);

                var product = await _productRepository.GetByIdAsync(productId);
                if (product == null)
                {
                    await _unitOfWork.RollbackTransactionAsync();
                    return StockMovementResult.CreateFailure("Ürün bulunamadı.");
                }

                var warehouse = await _warehouseRepository.GetByIdAsync(warehouseId);
                if (warehouse == null)
                {
                    await _unitOfWork.RollbackTransactionAsync();
                    return StockMovementResult.CreateFailure("Depo bulunamadı.");
                }

                // Manuel stok çıkışı: rezervasyona dokunma, yalnızca kullanılabilir stoktan düş;
                // yetersizse net hata döner (başka siparişin rezerve stoğu tüketilemez).
                product.IssueStock(warehouseId, quantity, notes, consumeReservation: false);

                var movement = new StockMovement
                {
                    ProductId = productId,
                    WarehouseId = warehouseId,
                    MovementType = MovementType.Out,
                    Quantity = quantity,
                    Date = DateTime.UtcNow,
                    UserId = userId,
                    Notes = notes
                };

                await _stockMovementRepository.AddAsync(movement);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                await _unitOfWork.CommitTransactionAsync(cancellationToken);

                return StockMovementResult.CreateSuccess(movement.Id);
            }
            catch (Exception ex) when (IsConcurrencyException(ex) && attempt < MaxRetryAttempts)
            {
                await _unitOfWork.RollbackTransactionAsync();
                _unitOfWork.ClearChangeTracker();
                // CANCEL-FIX: client-aborted requests must unblock the retry sleep.
                await Task.Delay(RetryDelay(attempt), cancellationToken);
                continue;
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackTransactionAsync();
                _unitOfWork.ClearChangeTracker();
                if (IsConcurrencyException(ex))
                {
                    return StockMovementResult.CreateFailure("Eşzamanlı güncelleme hatası. Lütfen tekrar deneyin.");
                }
                return StockMovementResult.CreateFailure(ex.Message);
            }
        }

        return StockMovementResult.CreateFailure("İşlem başarısız. Maksimum deneme sayısına ulaşıldı.");
    }

    public async Task<StockMovementResult> TransferStockAsync(int productId, int sourceWarehouseId, int destinationWarehouseId, decimal quantity, int? userId, string? notes, CancellationToken cancellationToken = default)
    {
        for (int attempt = 1; attempt <= MaxRetryAttempts; attempt++)
        {
            try
            {
                await _unitOfWork.BeginTransactionAsync(cancellationToken);
                // EŞZ-04: aynı ürüne eşzamanlı işlemler sıraya girer (çakışıp reddedilmez).
                await _productRepository.LockForStockUpdateAsync(new[] { productId }, cancellationToken);

                var product = await _productRepository.GetByIdAsync(productId);
                if (product == null)
                {
                    await _unitOfWork.RollbackTransactionAsync();
                    return StockMovementResult.CreateFailure("Ürün bulunamadı.");
                }

                var sourceWarehouse = await _warehouseRepository.GetByIdAsync(sourceWarehouseId);
                if (sourceWarehouse == null)
                {
                    await _unitOfWork.RollbackTransactionAsync();
                    return StockMovementResult.CreateFailure("Kaynak depo bulunamadı.");
                }

                var destinationWarehouse = await _warehouseRepository.GetByIdAsync(destinationWarehouseId);
                if (destinationWarehouse == null)
                {
                    await _unitOfWork.RollbackTransactionAsync();
                    return StockMovementResult.CreateFailure("Hedef depo bulunamadı.");
                }

                if (sourceWarehouseId == destinationWarehouseId)
                {
                    await _unitOfWork.RollbackTransactionAsync();
                    return StockMovementResult.CreateFailure("Kaynak ve hedef depo aynı olamaz.");
                }

                // Önce kaynak depodan çıkış: rezervasyona dokunma, yalnızca kullanılabilir stoktan düş
                // (transfer, kaynak depodaki başka siparişlerin rezerve stoğunu taşıyamaz).
                product.IssueStock(sourceWarehouseId, quantity, notes, consumeReservation: false);
                // Sonra hedef depoya giriş
                product.ReceiveStock(destinationWarehouseId, quantity, notes);

                var movement = new StockMovement
                {
                    ProductId = productId,
                    WarehouseId = sourceWarehouseId,
                    DestinationWarehouseId = destinationWarehouseId,
                    MovementType = MovementType.Transfer,
                    Quantity = quantity,
                    Date = DateTime.UtcNow,
                    UserId = userId,
                    Notes = notes
                };

                await _stockMovementRepository.AddAsync(movement);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                await _unitOfWork.CommitTransactionAsync(cancellationToken);

                return StockMovementResult.CreateSuccess(movement.Id);
            }
            catch (Exception ex) when (IsConcurrencyException(ex) && attempt < MaxRetryAttempts)
            {
                await _unitOfWork.RollbackTransactionAsync();
                _unitOfWork.ClearChangeTracker();
                // CANCEL-FIX: client-aborted requests must unblock the retry sleep.
                await Task.Delay(RetryDelay(attempt), cancellationToken);
                continue;
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackTransactionAsync();
                _unitOfWork.ClearChangeTracker();
                if (IsConcurrencyException(ex))
                {
                    return StockMovementResult.CreateFailure("Eşzamanlı güncelleme hatası. Lütfen tekrar deneyin.");
                }
                return StockMovementResult.CreateFailure(ex.Message);
            }
        }

        return StockMovementResult.CreateFailure("İşlem başarısız. Maksimum deneme sayısına ulaşıldı.");
    }

    public async Task<StockMovementResult> AdjustStockAsync(int productId, int warehouseId, decimal actualQuantity, int? userId, string? notes, CancellationToken cancellationToken = default)
    {
        for (int attempt = 1; attempt <= MaxRetryAttempts; attempt++)
        {
            try
            {
                await _unitOfWork.BeginTransactionAsync(cancellationToken);
                // EŞZ-04: aynı ürüne eşzamanlı işlemler sıraya girer (çakışıp reddedilmez).
                await _productRepository.LockForStockUpdateAsync(new[] { productId }, cancellationToken);

                var product = await _productRepository.GetByIdAsync(productId);
                if (product == null)
                {
                    await _unitOfWork.RollbackTransactionAsync();
                    return StockMovementResult.CreateFailure("Ürün bulunamadı.");
                }

                var warehouse = await _warehouseRepository.GetByIdAsync(warehouseId);
                if (warehouse == null)
                {
                    await _unitOfWork.RollbackTransactionAsync();
                    return StockMovementResult.CreateFailure("Depo bulunamadı.");
                }

                var stockLevel = product.StockLevels.FirstOrDefault(sl => sl.WarehouseId == warehouseId);
                var currentQuantity = stockLevel?.Quantity ?? 0;
                var difference = actualQuantity - currentQuantity;

                if (difference == 0)
                {
                    await _unitOfWork.RollbackTransactionAsync();
                    return StockMovementResult.CreateFailure("Stok zaten belirtilen değerde.");
                }

                // FON-14: sayım her zaman kaydedilir. Önceden negatif düzeltme yalnızca serbest stoktan
                // düşülebildiği için sayım rezerve miktarın altında çıkınca reddediliyordu; artık
                // rezervasyonlar korunur ve etkilenen siparişler StockCountShortageEvent ile bildirilir.
                product.RecordStockCount(warehouseId, actualQuantity, notes);

                var movement = new StockMovement
                {
                    ProductId = productId,
                    WarehouseId = warehouseId,
                    MovementType = MovementType.Adjustment,
                    Quantity = Math.Abs(difference),
                    QuantityDelta = difference,
                    Date = DateTime.UtcNow,
                    UserId = userId,
                    Notes = string.IsNullOrWhiteSpace(notes)
                        ? $"Sayım: {currentQuantity} → {actualQuantity}"
                        : $"{notes} (Sayım: {currentQuantity} → {actualQuantity})"
                };

                await _stockMovementRepository.AddAsync(movement);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                await _unitOfWork.CommitTransactionAsync(cancellationToken);

                return StockMovementResult.CreateSuccess(movement.Id);
            }
            catch (Exception ex) when (IsConcurrencyException(ex) && attempt < MaxRetryAttempts)
            {
                await _unitOfWork.RollbackTransactionAsync();
                _unitOfWork.ClearChangeTracker();
                // CANCEL-FIX: client-aborted requests must unblock the retry sleep.
                await Task.Delay(RetryDelay(attempt), cancellationToken);
                continue;
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackTransactionAsync();
                _unitOfWork.ClearChangeTracker();
                if (IsConcurrencyException(ex))
                {
                    return StockMovementResult.CreateFailure("Eşzamanlı güncelleme hatası. Lütfen tekrar deneyin.");
                }
                return StockMovementResult.CreateFailure(ex.Message);
            }
        }

        return StockMovementResult.CreateFailure("İşlem başarısız. Maksimum deneme sayısına ulaşıldı.");
    }

    public async Task<StockMovementResult> ReturnStockAsync(int productId, int warehouseId, decimal quantity, int? userId, string? notes, CancellationToken cancellationToken = default)
    {
        for (int attempt = 1; attempt <= MaxRetryAttempts; attempt++)
        {
            try
            {
                await _unitOfWork.BeginTransactionAsync(cancellationToken);
                // EŞZ-04: aynı ürüne eşzamanlı işlemler sıraya girer (çakışıp reddedilmez).
                await _productRepository.LockForStockUpdateAsync(new[] { productId }, cancellationToken);

                var product = await _productRepository.GetByIdAsync(productId);
                if (product == null)
                {
                    await _unitOfWork.RollbackTransactionAsync();
                    return StockMovementResult.CreateFailure("Ürün bulunamadı.");
                }

                var warehouse = await _warehouseRepository.GetByIdAsync(warehouseId);
                if (warehouse == null)
                {
                    await _unitOfWork.RollbackTransactionAsync();
                    return StockMovementResult.CreateFailure("Depo bulunamadı.");
                }

                // İade = Giriş işlemi
                product.ReceiveStock(warehouseId, quantity, notes);

                var movement = new StockMovement
                {
                    ProductId = productId,
                    WarehouseId = warehouseId,
                    MovementType = MovementType.Return,
                    Quantity = quantity,
                    Date = DateTime.UtcNow,
                    UserId = userId,
                    Notes = notes
                };

                await _stockMovementRepository.AddAsync(movement);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                await _unitOfWork.CommitTransactionAsync(cancellationToken);

                return StockMovementResult.CreateSuccess(movement.Id);
            }
            catch (Exception ex) when (IsConcurrencyException(ex) && attempt < MaxRetryAttempts)
            {
                await _unitOfWork.RollbackTransactionAsync();
                _unitOfWork.ClearChangeTracker();
                // CANCEL-FIX: client-aborted requests must unblock the retry sleep.
                await Task.Delay(RetryDelay(attempt), cancellationToken);
                continue;
            }
            catch (Exception ex)
            {
                await _unitOfWork.RollbackTransactionAsync();
                _unitOfWork.ClearChangeTracker();
                if (IsConcurrencyException(ex))
                {
                    return StockMovementResult.CreateFailure("Eşzamanlı güncelleme hatası. Lütfen tekrar deneyin.");
                }
                return StockMovementResult.CreateFailure(ex.Message);
            }
        }

        return StockMovementResult.CreateFailure("İşlem başarısız. Maksimum deneme sayısına ulaşıldı.");
    }
}

