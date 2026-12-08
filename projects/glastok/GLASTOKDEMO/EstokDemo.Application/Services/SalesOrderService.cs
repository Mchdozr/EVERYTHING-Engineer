using AutoMapper;
using EstokDemo.Application.DTOs;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace EstokDemo.Application.Services;

public class SalesOrderService : ISalesOrderService
{
    private readonly ISalesOrderRepository _orderRepository;
    private readonly ICustomerRepository _customerRepository;
    private readonly IProductRepository _productRepository;
    private readonly IUserRepository _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;
    private readonly INotificationService _notificationService;
    private readonly ILogger<SalesOrderService> _logger;

    public SalesOrderService(
        ISalesOrderRepository orderRepository,
        ICustomerRepository customerRepository,
        IProductRepository productRepository,
        IUserRepository userRepository,
        IUnitOfWork unitOfWork,
        IMapper mapper,
        INotificationService notificationService,
        ILogger<SalesOrderService> logger)
    {
        _orderRepository = orderRepository;
        _customerRepository = customerRepository;
        _productRepository = productRepository;
        _userRepository = userRepository;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
        _notificationService = notificationService;
        _logger = logger;
    }

    public async Task<PagedResultDto<SalesOrderDto>> GetOrdersAsync(int pageNumber, int pageSize, int? status = null, int? customerId = null)
        => await GetOrdersAsync(pageNumber, pageSize, status, customerId, CancellationToken.None);

    public async Task<PagedResultDto<SalesOrderDto>> GetOrdersAsync(
        int pageNumber,
        int pageSize,
        int? status,
        int? customerId,
        CancellationToken cancellationToken)
    {
        (pageNumber, pageSize) = Common.PaginationGuards.Clamp(pageNumber, pageSize);

        OrderStatus? orderStatus = status.HasValue ? (OrderStatus)status.Value : null;
        var (items, totalCount) = await _orderRepository.GetPagedAsync(
            pageNumber,
            pageSize,
            orderStatus,
            customerId,
            cancellationToken);
        return new PagedResultDto<SalesOrderDto>
        {
            Items = _mapper.Map<List<SalesOrderDto>>(items),
            TotalCount = totalCount,
            PageNumber = pageNumber,
            PageSize = pageSize
        };
    }

    public async Task<SalesOrderDto?> GetOrderByIdAsync(int id)
        => await GetOrderByIdAsync(id, CancellationToken.None);

    public async Task<SalesOrderDto?> GetOrderByIdAsync(
        int id,
        CancellationToken cancellationToken)
    {
        var order = await _orderRepository.GetByIdWithItemsAsync(id, cancellationToken);
        return order == null ? null : _mapper.Map<SalesOrderDto>(order);
    }

    public async Task<SalesOrderDto> CreateOrderAsync(CreateSalesOrderDto dto, int userId)
    {
        if (!await _customerRepository.ExistsAsync(dto.CustomerId))
            throw new InvalidOperationException("Müşteri bulunamadı.");

        var order = new SalesOrder
        {
            CustomerId = dto.CustomerId,
            WarehouseId = dto.WarehouseId,
            Notes = dto.Notes,
            DeliveryAddress = dto.DeliveryAddress,
            CreatedByUserId = userId,
            CreatedAt = DateTime.UtcNow,
            Status = OrderStatus.Draft
        };

        foreach (var itemDto in dto.Items)
        {
            var product = await _productRepository.GetByIdAsync(itemDto.ProductId)
                ?? throw new InvalidOperationException($"Ürün bulunamadı: {itemDto.ProductId}");

            // Pasif urun draft'a eklenip Confirm asamasinda yanilticıi "pasif urun" hatasi
            // vermek yerine yaratim asamasinda red et.
            if (!product.IsActive)
                throw new InvalidOperationException($"Pasif ürün siparişe eklenemez: {product.Name}");

            if (itemDto.Quantity <= 0)
                throw new InvalidOperationException($"Miktar sıfırdan büyük olmalı: {product.Name}");
            // FON-18: adet tam sayı, metre en fazla 2 ondalık...
            product.EnsureQuantityPrecision(itemDto.Quantity);

            var item = new SalesOrderItem
            {
                ProductId = product.Id,
                ProductName = product.Name,
                ProductCode = product.Code.Value,
                Quantity = itemDto.Quantity,
                UnitSymbol = product.UnitSymbol,
                UnitPrice = itemDto.UnitPrice > 0 ? itemDto.UnitPrice : product.UnitPrice.Amount,
                VatRate = itemDto.VatRate,
                DiscountRate = itemDto.DiscountRate
            };
            item.Calculate();
            order.Items.Add(item);
        }

        if (!order.Items.Any())
            throw new InvalidOperationException("Boş sipariş oluşturulamaz.");

        order.RecalculateTotals();

        // EŞZ-01: numara, siparişi ekleyen transaction içinde sayaçtan alınır (çakışmasız, boşluksuz).
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            order.OrderNumber = await _orderRepository.GenerateOrderNumberAsync();
            await _orderRepository.AddAsync(order);
            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }

        var result = _mapper.Map<SalesOrderDto>(await _orderRepository.GetByIdWithItemsAsync(order.Id));

        try
        {
            var customer = await _customerRepository.GetByIdAsync(dto.CustomerId);
            var customerName = customer?.CompanyName ?? customer?.Name ?? "Bilinmiyor";
            var createdByUser = await _userRepository.GetByIdAsync(userId);
            var createdByName = createdByUser?.Username ?? "Bilinmiyor";

            await _notificationService.CreateNewSalesOrderNotificationAsync(
                order.OrderNumber, customerName, createdByName);

            var orderItems = order.Items.Select(i => (i.ProductName, i.Quantity, i.UnitSymbol));
            await _notificationService.CreateDetailedSalesOrderNotificationAsync(
                order.OrderNumber, order.CreatedAt,
                createdByName, orderItems,
                !string.IsNullOrWhiteSpace(order.DeliveryAddress));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Siparis sonrasi bildirimler (DB/Telegram) gonderilemedi. Siparis: {OrderNumber}", order.OrderNumber);
        }

        return result;
    }

    public async Task ConfirmOrderAsync(int id, int confirmedByUserId)
    {
        // Concurrency-fix: stok rezervasyonu RowVersion concurrency token ile korunuyor;
        // ayni stockLevel/product satirini eszamanli kullanan iki Confirm akisinda biri
        // DbUpdateConcurrencyException atar. InventoryService ile ayni pattern: birkac kez
        // tracker'i temizleyip retry et — kullaniciya 500 yerine ya basarili commit, ya temiz
        // 4xx ("yetersiz stok") veya max retry sonrasi "tekrar deneyin" hatasi don.
        const int maxRetryAttempts = 3;
        const int retryDelayMs = 100;

        for (int attempt = 1; attempt <= maxRetryAttempts; attempt++)
        {
            await _unitOfWork.BeginTransactionAsync();
            try
            {
                // EŞZ-04: siparişteki ürünler, sipariş ve ürünleri okunmadan önce kilitlenir.
                await _productRepository.LockForStockUpdateAsync(await _orderRepository.GetItemProductIdsAsync(id));
                var order = await _orderRepository.GetByIdWithItemsAsync(id)
                    ?? throw new InvalidOperationException("Sipariş bulunamadı.");

                if (!order.WarehouseId.HasValue)
                    throw new InvalidOperationException("Sipariş onaylamak için depo seçilmiş olmalı.");

                // Ayni urun birden fazla satirda ise (farkli lot/batch) tek tek bakmak yarisi
                // yaratir: her satir AvailableQuantity'yi yeterli gorur ama toplam talep stogu
                // asabilir; ilk Reserve gecer, ikinci Reserve mid-transaction patlar. ProductId
                // basina toplam talebi tek check + tek reserve yap.
                var quantitiesByProduct = order.Items
                    .GroupBy(i => i.ProductId)
                    .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));

                var productsByProductId = new Dictionary<int, Product>();
                foreach (var item in order.Items)
                {
                    if (productsByProductId.ContainsKey(item.ProductId)) continue;
                    var product = item.Product
                        ?? throw new InvalidOperationException($"Ürün bulunamadı: {item.ProductId}");
                    productsByProductId[item.ProductId] = product;
                }

                foreach (var (productId, totalQty) in quantitiesByProduct)
                {
                    var product = productsByProductId[productId];
                    var stockLevel = product.StockLevels.FirstOrDefault(s => s.WarehouseId == order.WarehouseId.Value);
                    if (stockLevel == null || stockLevel.AvailableQuantity < totalQty)
                    {
                        var available = stockLevel?.AvailableQuantity ?? 0;
                        throw new InvalidOperationException(
                            $"Yetersiz stok: {product.Name} (kullanılabilir: {available}, talep: {totalQty})");
                    }
                }

                order.Confirm();

                foreach (var (productId, totalQty) in quantitiesByProduct)
                {
                    var product = productsByProductId[productId];
                    product.ReserveStock(order.WarehouseId.Value, totalQty,
                        $"Sipariş rezervasyonu: {order.OrderNumber}");
                    await _productRepository.UpdateAsync(product);
                }

                await _orderRepository.UpdateAsync(order);
                await _unitOfWork.SaveChangesAsync();
                await _unitOfWork.CommitTransactionAsync();

                try
                {
                    var confirmer = await _userRepository.GetByIdAsync(confirmedByUserId);
                    await _notificationService.CreateSalesOrderConfirmedNotificationAsync(
                        order.OrderNumber, confirmer?.Username ?? "?");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Siparis onay bildirimi gonderilemedi. Siparis: {OrderNumber}", order.OrderNumber);
                }

                return;
            }
            catch (Exception ex) when (IsConcurrencyException(ex) && attempt < maxRetryAttempts)
            {
                await _unitOfWork.RollbackTransactionAsync();
                _unitOfWork.ClearChangeTracker();
                await Task.Delay(retryDelayMs * attempt + Random.Shared.Next(0, retryDelayMs));
            }
            catch
            {
                await _unitOfWork.RollbackTransactionAsync();
                throw;
            }
        }

        throw new InvalidOperationException("Eşzamanlı güncelleme hatası. Lütfen tekrar deneyin.");
    }

    private static bool IsConcurrencyException(Exception ex)
    {
        if (ex is DbUpdateConcurrencyException) return true;
        if (ex.GetType().Name.Contains("ConcurrencyException")) return true;
        if (ex.InnerException?.GetType().Name.Contains("ConcurrencyException") == true) return true;
        // SQL Server deadlock victim (1205)
        for (var cur = ex; cur != null; cur = cur.InnerException)
        {
            var typeName = cur.GetType().FullName ?? string.Empty;
            if (typeName.Contains("SqlException") &&
                cur.GetType().GetProperty("Number")?.GetValue(cur) is int errNum && errNum == 1205)
            {
                return true;
            }
        }
        return false;
    }

    public async Task UpdateFulfillmentStatusAsync(int id, int newStatus, int updatedByUserId)
    {
        var fulfillmentStatus = (FulfillmentStatus)newStatus;
        var order = await _orderRepository.GetByIdWithItemsAsync(id)
            ?? throw new InvalidOperationException("Sipariş bulunamadı.");

        order.UpdateFulfillmentStatus(fulfillmentStatus);
        await _orderRepository.UpdateAsync(order);
        await _unitOfWork.SaveChangesAsync();

        var updatedBy = await _userRepository.GetByIdAsync(updatedByUserId);
        var updatedByName = updatedBy?.Username ?? "?";

        try
        {
            await _notificationService.CreateFulfillmentStatusNotificationAsync(
                order.OrderNumber, fulfillmentStatus, updatedByName);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Kargo durumu Telegram/DB bildirimi gonderilemedi. Siparis: {OrderNumber}", order.OrderNumber);
        }
    }

    public async Task CancelOrderAsync(int id, int? ownDraftOnlyUserId = null)
    {
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            // EŞZ-04: rezervasyon iadesi güncel stok satırına yazılsın diye ürünler önce kilitlenir.
            await _productRepository.LockForStockUpdateAsync(await _orderRepository.GetItemProductIdsAsync(id));
            var order = await _orderRepository.GetByIdWithItemsAsync(id)
                ?? throw new InvalidOperationException("Sipariş bulunamadı.");

            // GÜV-05: Satış rolüne iptal yetkisi kendi taslağının kilitlediği stoğu serbest bırakması
            // için verildi (UserPermissionsTemplates notu); onaylı / başkasının siparişi kapsam dışı.
            if (ownDraftOnlyUserId.HasValue
                && (order.Status != OrderStatus.Draft || order.CreatedByUserId != ownDraftOnlyUserId.Value))
            {
                throw new UnauthorizedAccessException(
                    "Satış rolü yalnızca kendi oluşturduğu taslak siparişi iptal edebilir.");
            }

            var shouldReleaseReservations = order.Status == OrderStatus.Confirmed
                && order.WarehouseId.HasValue;

            order.Cancel();

            if (shouldReleaseReservations)
            {
                // Ayni urun birden fazla satirda olabilir; ProductId basina toplam talebi
                // aggregate et ki ReservedQuantity tek StockLevel uzerinden bir kez ve dogru
                // miktarda serbest birakilsin (satir bazli release ayni stockLevel'i defalarca
                // okuyup asiri release ederdi).
                var quantitiesByProduct = order.Items
                    .GroupBy(i => i.ProductId)
                    .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));

                var productsById = new Dictionary<int, Product>();
                foreach (var item in order.Items)
                {
                    if (item.Product != null && !productsById.ContainsKey(item.ProductId))
                        productsById[item.ProductId] = item.Product;
                }

                foreach (var (productId, totalQty) in quantitiesByProduct)
                {
                    if (!productsById.TryGetValue(productId, out var product)) continue;

                    // CLAMP: rezervasyonun bir kismi (hatali/legacy bir akisla) onceden tuketilmis
                    // olabilir; bu durumda ReservedQuantity < totalQty olur ve clamp'siz release
                    // exception firlatarak iptali tumuyle engellerdi (cikmaz). Math.Min ile iptal
                    // her zaman mumkun; saglikli akista clamp no-op'tur.
                    var stockLevel = product.StockLevels.FirstOrDefault(s => s.WarehouseId == order.WarehouseId!.Value);
                    var reserved = stockLevel?.ReservedQuantity ?? 0;
                    var releaseQty = Math.Min(totalQty, reserved);
                    if (releaseQty <= 0) continue;

                    product.ReleaseReservation(order.WarehouseId!.Value, releaseQty,
                        $"Sipariş iptali: {order.OrderNumber}");
                    await _productRepository.UpdateAsync(product);
                }
            }

            await _orderRepository.UpdateAsync(order);
            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }
}
