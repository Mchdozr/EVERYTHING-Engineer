using AutoMapper;
using EstokDemo.Application.DTOs;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Exceptions;
using EstokDemo.Core.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Application.Services;

public class InvoiceService : IInvoiceService
{
    private readonly IInvoiceRepository _invoiceRepository;
    private readonly ISalesOrderRepository _orderRepository;
    private readonly ICustomerRepository _customerRepository;
    private readonly IProductRepository _productRepository;
    private readonly IStockMovementRepository _stockMovementRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMapper _mapper;
    private readonly IIdempotencyRepository _idempotencyRepository;
    private readonly ICompanyProfileRepository _companyProfileRepository;

    public InvoiceService(
        IInvoiceRepository invoiceRepository,
        ISalesOrderRepository orderRepository,
        ICustomerRepository customerRepository,
        IProductRepository productRepository,
        IStockMovementRepository stockMovementRepository,
        IUnitOfWork unitOfWork,
        IMapper mapper,
        IIdempotencyRepository idempotencyRepository,
        ICompanyProfileRepository companyProfileRepository)
    {
        _invoiceRepository = invoiceRepository;
        _orderRepository = orderRepository;
        _customerRepository = customerRepository;
        _productRepository = productRepository;
        _stockMovementRepository = stockMovementRepository;
        _unitOfWork = unitOfWork;
        _mapper = mapper;
        _idempotencyRepository = idempotencyRepository;
        _companyProfileRepository = companyProfileRepository;
    }

    public async Task<PagedResultDto<InvoiceDto>> GetInvoicesAsync(int pageNumber, int pageSize, int? status = null, int? customerId = null)
        => await GetInvoicesAsync(pageNumber, pageSize, status, customerId, CancellationToken.None);

    public async Task<PagedResultDto<InvoiceDto>> GetInvoicesAsync(
        int pageNumber,
        int pageSize,
        int? status,
        int? customerId,
        CancellationToken cancellationToken)
    {
        (pageNumber, pageSize) = Common.PaginationGuards.Clamp(pageNumber, pageSize);

        InvoiceStatus? invoiceStatus = status.HasValue ? (InvoiceStatus)status.Value : null;
        var (items, totalCount) = await _invoiceRepository.GetPagedAsync(
            pageNumber,
            pageSize,
            invoiceStatus,
            customerId,
            cancellationToken);
        return new PagedResultDto<InvoiceDto>
        {
            Items = _mapper.Map<List<InvoiceDto>>(items),
            TotalCount = totalCount,
            PageNumber = pageNumber,
            PageSize = pageSize
        };
    }

    public async Task<InvoiceDto?> GetInvoiceByIdAsync(int id)
        => await GetInvoiceByIdAsync(id, CancellationToken.None);

    public async Task<InvoiceDto?> GetInvoiceByIdAsync(int id, CancellationToken cancellationToken)
    {
        var invoice = await _invoiceRepository.GetByIdWithItemsAsync(id, cancellationToken);
        return invoice == null ? null : _mapper.Map<InvoiceDto>(invoice);
    }

    public async Task<(InvoicePartyDto? Seller, InvoicePartyDto? Buyer)> GetPdfPartiesAsync(int id)
    {
        var invoice = await _invoiceRepository.GetByIdAsync(id)
            ?? throw new NotFoundException("Fatura", id);

        var seller = InvoicePartyDto.FromSnapshotJson(invoice.SellerSnapshotJson);
        if (seller == null && await _companyProfileRepository.GetActiveAsync() is { } company)
            seller = InvoicePartyDto.FromCompany(company);

        var buyer = InvoicePartyDto.FromSnapshotJson(invoice.BuyerSnapshotJson);
        if (buyer == null && await _customerRepository.GetByIdIncludingInactiveAsync(invoice.CustomerId) is { } customer)
            buyer = InvoicePartyDto.FromCustomer(customer);

        return (seller, buyer);
    }

    public async Task<InvoiceDto> CreateInvoiceAsync(CreateInvoiceDto dto, int userId)
    {
        var invoice = await BuildDirectInvoiceAsync(dto, userId);

        // EŞZ-01: numara, faturayı ekleyen transaction içinde sayaçtan alınır; eşzamanlı isteklerde
        // çakışmaz (önceden MAX+1 ile aynı numara alınıp 20 paralel istekte 8'i 500 dönüyordu).
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            invoice.InvoiceNumber = await _invoiceRepository.GenerateInvoiceNumberAsync();
            await _invoiceRepository.AddAsync(invoice);
            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }

        return _mapper.Map<InvoiceDto>(await _invoiceRepository.GetByIdWithItemsAsync(
            invoice.Id,
            CancellationToken.None));
    }

    public async Task<InvoiceDto> CreateInvoiceFromOrderAsync(CreateInvoiceFromOrderDto dto, int userId)
    {
        // Eszamanli iki istek ayni siparise iki fatura olusturmasin diye aktif-fatura
        // kontrolu + fatura insertini tek transaction icine al. Onceden order.MarkAsInvoiced()
        // bu garantiyi sagliyordu (siparis Invoiced'a kilitlenince ikinci from-order
        // "Sadece onaylanmis..." ile reddediliyordu); ancak bu, siparisi Draft fatura asamasinda
        // kalici kilitleyip cikmaza sokuyordu. Artik siparis Confirmed kaliyor ve fatura yalnizca
        // KESILDIGINDE (Issue) Invoiced'a geciyor; bu nedenle "siparise zaten aktif (iptal
        // edilmemis) fatura var mi?" kontrolu ile ikinci fatura olusumunu burada engelliyoruz.
        // DB-level unique index InvoiceNumber icin son savunma olmaya devam ediyor.
        await _unitOfWork.BeginTransactionAsync();
        int invoiceId;
        try
        {
            var order = await _orderRepository.GetByIdWithItemsAsync(dto.SalesOrderId)
                ?? throw new InvalidOperationException("Sipariş bulunamadı.");

            if (order.Status != OrderStatus.Confirmed)
                throw new InvalidOperationException("Sadece onaylanmış siparişlerden fatura oluşturulabilir.");

            // Siparis Confirmed kaldigi icin (MarkAsInvoiced artik creation'da cagrilmiyor)
            // ayni siparise birden fazla aktif fatura kesilmesini engelle.
            if (await _invoiceRepository.HasActiveInvoiceForOrderAsync(order.Id))
                throw new InvalidOperationException("Bu sipariş için zaten aktif bir fatura mevcut.");

            ValidateDueDate(dto.DueDate);

            // GUVENLIK: Rezervasyon, ConfirmOrderAsync sirasinda order.WarehouseId'de
            // birakildi. dto.WarehouseId farkli bir depoya issue edilirse: (a) o depoda
            // rezervasyon yok -> ozgur stoktan dusuluyor; (b) order.WarehouseId'de
            // rezervasyon hic serbest birakilmiyor -> stok kalici kilitleniyor.
            // Cozum: depo override'ini reddet. Transfer gerekiyorsa once siparis depo
            // degisikligi yapilmali.
            if (dto.WarehouseId.HasValue && order.WarehouseId.HasValue
                && dto.WarehouseId.Value != order.WarehouseId.Value)
            {
                throw new InvalidOperationException(
                    "Fatura deposu, sipariş deposu ile aynı olmalı. Rezervasyon transferi için siparişi güncelleyin.");
            }

            var invoice = new Invoice
            {
                InvoiceNumber = await _invoiceRepository.GenerateInvoiceNumberAsync(),
                Type = InvoiceType.Sales,
                CustomerId = order.CustomerId,
                SalesOrderId = order.Id,
                WarehouseId = dto.WarehouseId ?? order.WarehouseId,
                DueDate = dto.DueDate,
                Notes = dto.Notes ?? order.Notes,
                CreatedByUserId = userId,
                Status = InvoiceStatus.Draft
            };

            foreach (var orderItem in order.Items)
            {
                var item = new InvoiceItem
                {
                    ProductId = orderItem.ProductId,
                    ProductName = orderItem.ProductName,
                    ProductCode = orderItem.ProductCode,
                    Quantity = orderItem.Quantity,
                    UnitSymbol = orderItem.UnitSymbol,
                    UnitPrice = orderItem.UnitPrice,
                    VatRate = orderItem.VatRate,
                    DiscountRate = orderItem.DiscountRate
                };
                item.Calculate();
                invoice.Items.Add(item);
            }

            invoice.RecalculateTotals();

            // ÖNEMLİ: Sipariş Confirmed kalır. MarkAsInvoiced YALNIZCA fatura kesildiğinde
            // (IssueInvoiceAsync) çağrılır. Böylece yanlış kesilen Draft fatura silinebilir ve
            // sipariş tekrar faturalanabilir; rezervasyon kilitlenmez.
            await _invoiceRepository.AddAsync(invoice);
            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
            invoiceId = invoice.Id;
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }

        return _mapper.Map<InvoiceDto>(await _invoiceRepository.GetByIdWithItemsAsync(
            invoiceId,
            CancellationToken.None));
    }

    /// <summary>
    /// Hızlı Satış (UI-02 / FON-06): faturayı oluşturup aynı transaction'da keser. Stok yetersizse
    /// hiçbir şey kaydedilmez. Önceden "oluştur → kes" iki ayrı istekti; kesme başarısız olunca
    /// sahipsiz taslak fatura ve numara boşluğu kalıyordu (20 kasiyerlik yarışta 7 taslak).
    /// </summary>
    public async Task<InvoiceDto> CreateAndIssueInvoiceAsync(CreateInvoiceDto dto, int userId, string? idempotencyKey = null)
    {
        // FON-06: aynı Idempotency-Key ile tekrar gelen istek (ağ kopması sonrası tekrar gönderim,
        // çift tıklama) ikinci bir satış açmaz; ilk satışın faturası döner.
        if (idempotencyKey != null
            && await _idempotencyRepository.FindAsync(userId, idempotencyKey) is { ResultId: int previousId })
        {
            return await MapInvoiceAsync(previousId);
        }

        Invoice invoice;
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            IdempotencyRecord? record = null;
            if (idempotencyKey != null)
            {
                // Anahtar transaction'ın başında yazılır: aynı anahtarla eşzamanlı ikinci istek bu
                // satırın kilidinde bekler, ilki bitince birincil anahtar çakışmasıyla aşağıda yakalanır.
                record = new IdempotencyRecord { UserId = userId, Key = idempotencyKey, Operation = QuickSaleOperation };
                await _idempotencyRepository.AddAsync(record);
                await _unitOfWork.SaveChangesAsync();
            }

            // EŞZ-04: aynı ürünü satan eşzamanlı hızlı satışlar sıraya girer (çakışıp reddedilmez).
            await _productRepository.LockForStockUpdateAsync(dto.Items.Select(item => item.ProductId));
            invoice = await BuildDirectInvoiceAsync(dto, userId);
            EnsureFreeStock(invoice);
            invoice.InvoiceNumber = await _invoiceRepository.GenerateInvoiceNumberAsync();
            await _invoiceRepository.AddAsync(invoice);
            await _unitOfWork.SaveChangesAsync();

            await ApplyIssueAsync(invoice);
            if (record != null)
                record.ResultId = invoice.Id;
            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
        }
        catch (DbUpdateException) when (idempotencyKey != null)
        {
            await _unitOfWork.RollbackTransactionAsync();
            _unitOfWork.ClearChangeTracker();
            // Aynı anahtarla eşzamanlı istek önce tamamlandıysa onun sonucunu dön.
            if (await _idempotencyRepository.FindAsync(userId, idempotencyKey) is { ResultId: int concurrentId })
                return await MapInvoiceAsync(concurrentId);
            throw;
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }

        // Fırsatçı temizlik: 1 günden eski anahtarlar (tablo küçük kalsın).
        await _idempotencyRepository.DeleteOlderThanAsync(DateTime.UtcNow.AddDays(-1));

        return await MapInvoiceAsync(invoice.Id);
    }

    private const string QuickSaleOperation = "invoice.quick-sale";

    private async Task<InvoiceDto> MapInvoiceAsync(int invoiceId)
        => _mapper.Map<InvoiceDto>(await _invoiceRepository.GetByIdWithItemsAsync(invoiceId, CancellationToken.None));

    private async Task<Invoice> BuildDirectInvoiceAsync(CreateInvoiceDto dto, int userId)
    {
        if (!await _customerRepository.ExistsAsync(dto.CustomerId))
            throw new InvalidOperationException("Müşteri bulunamadı.");

        if (!dto.WarehouseId.HasValue)
            throw new InvalidOperationException("Depo seçimi zorunludur. Stok hareketleri için depo gereklidir.");

        // FON-03: doğrudan faturaya sipariş bağlanırsa siparişten-fatura kuralları (sipariş durumu,
        // kalemler/tutarlar, tek aktif fatura) atlanıyordu: 3 adetlik sipariş 1 TL'lik faturayla kapanıyordu.
        if (dto.SalesOrderId.HasValue)
            throw new InvalidOperationException(
                "Siparişe bağlı fatura yalnızca siparişten fatura oluşturma ile oluşturulabilir.");

        ValidateDueDate(dto.DueDate);

        var invoice = new Invoice
        {
            Type = InvoiceType.Sales,
            CustomerId = dto.CustomerId,
            WarehouseId = dto.WarehouseId,
            DueDate = dto.DueDate,
            Notes = dto.Notes,
            CreatedByUserId = userId,
            Status = InvoiceStatus.Draft
        };

        foreach (var itemDto in dto.Items)
        {
            var product = await _productRepository.GetByIdAsync(itemDto.ProductId)
                ?? throw new InvalidOperationException($"Ürün bulunamadı: {itemDto.ProductId}");

            if (!product.IsActive)
                throw new InvalidOperationException($"Pasif ürün faturaya eklenemez: {product.Name}");

            if (itemDto.Quantity <= 0)
                throw new InvalidOperationException($"Miktar sıfırdan büyük olmalı: {product.Name}");
            // FON-18: adet tam sayı, metre en fazla 2 ondalık...
            product.EnsureQuantityPrecision(itemDto.Quantity);

            var item = new InvoiceItem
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
            // Hızlı Satış aynı transaction'da keser; kesme mantığı item.Product üzerinden stok düşer.
            item.Product = product;
            invoice.Items.Add(item);
        }

        if (!invoice.Items.Any())
            throw new InvalidOperationException("Boş fatura oluşturulamaz.");

        invoice.RecalculateTotals();

        return invoice;
    }

    // Ürün başına toplam talep, faturanın deposundaki serbest (rezerve dışı) stokla karşılaştırılır;
    // ürün adını içeren net mesaj döner (Product.IssueStock mesajında ürün adı yok).
    private static void EnsureFreeStock(Invoice invoice)
    {
        foreach (var line in invoice.Items.GroupBy(i => i.ProductId))
        {
            var product = line.First().Product
                ?? throw new InvalidOperationException($"Ürün bulunamadı: {line.Key}");
            var requested = line.Sum(i => i.Quantity);
            var available = product.StockLevels
                .FirstOrDefault(s => s.WarehouseId == invoice.WarehouseId)?.AvailableQuantity ?? 0;
            if (available < requested)
                throw new InvalidOperationException(
                    $"Yetersiz stok: {product.Name} (kullanılabilir: {available}, istenen: {requested})");
        }
    }

    public async Task IssueInvoiceAsync(int id)
    {
        // TOCTOU-fix: invoice + order read'leri ve quantity dictionary'leri eskiden
        // BeginTransactionAsync'in DISINDA hesaplaniyordu — iki invoice ayni order'a
        // partial-fulfillment yaparken stale rezervasyon hesabi ile asiri/eksik release
        // riski vardi. Tum read+aggregate islemlerini transaction icine aldik; concurrent
        // diger akisin commit ettigi bir guncel kalemi bizim transaction da gorur ve
        // RowVersion uzerinden conflict atar (retry path icin de hazir).
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            // EŞZ-04: faturadaki ürünler, fatura ve ürünleri okunmadan önce kilitlenir.
            await _productRepository.LockForStockUpdateAsync(await _invoiceRepository.GetItemProductIdsAsync(id));
            var invoice = await _invoiceRepository.GetByIdWithItemsAsync(id)
                ?? throw new InvalidOperationException("Fatura bulunamadı.");

            await ApplyIssueAsync(invoice);
            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    // Kesimin stok / rezervasyon / sipariş etkileri. Çağıran açık bir transaction içinde olmalı.
    private async Task ApplyIssueAsync(Invoice invoice)
    {
        if (!invoice.WarehouseId.HasValue)
            throw new InvalidOperationException("Fatura kesimi için depo zorunludur. Lütfen faturada depo seçiniz.");

        // Sipariş bağlı faturalarda kalıntı rezervasyonu serbest bırakmak için
        // orijinal sipariş kalemlerini topla — transaction icinde, snapshot tutarli.
        // order referansı, fatura kesilince siparişi Invoiced'a geçirmek için de kullanılır.
        SalesOrder? order = null;
        Dictionary<int, decimal>? orderQuantitiesByProduct = null;
        if (invoice.SalesOrderId.HasValue)
        {
            order = await _orderRepository.GetByIdWithItemsAsync(invoice.SalesOrderId.Value);
            if (order != null)
            {
                orderQuantitiesByProduct = order.Items
                    .GroupBy(i => i.ProductId)
                    .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));
            }
        }

        // Sipariş bağlı fatura kendi rezervasyonunu tüketir (consumeReservation:true);
        // standalone fatura (SalesOrderId yok) yalnızca serbest (kullanılabilir) stoktan
        // düşer (consumeReservation:false) — başka bir siparişin rezervasyonunu yiyemez.
        var consumeReservation = invoice.SalesOrderId.HasValue;

        // Fatura kalemlerini de ProductId basina aggregate et: ayni urun birden fazla
        // satirda olabilir (lot/batch ayrimi). Aksi halde her satir icin reservedQty
        // ile tek satir miktari karsilastirilir, leftover defalarca release edilir ve
        // ikinci iterasyon "yetersiz rezerve" exception'i ile transaction roll back olur.
        var invoiceQuantitiesByProduct = invoice.Items
            .GroupBy(i => i.ProductId)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));
        var releasedReservationProducts = new HashSet<int>();

        invoice.Issue();

        // FON-13: kesim anındaki satıcı/alıcı kimliği saklanır; sonradan değişen firma profili veya
        // müşteri adresi kesilmiş faturanın PDF'ini değiştirmez.
        var company = await _companyProfileRepository.GetActiveAsync();
        var customer = await _customerRepository.GetByIdIncludingInactiveAsync(invoice.CustomerId);
        invoice.SellerSnapshotJson = company == null ? null : InvoicePartyDto.FromCompany(company).ToSnapshotJson();
        invoice.BuyerSnapshotJson = customer == null ? null : InvoicePartyDto.FromCustomer(customer).ToSnapshotJson();

        foreach (var item in invoice.Items)
        {
            var stockMovement = new StockMovement
            {
                ProductId = item.ProductId,
                WarehouseId = invoice.WarehouseId.Value,
                MovementType = MovementType.Sale,
                Quantity = item.Quantity,
                Date = DateTime.UtcNow,
                UserId = invoice.CreatedByUserId,
                Notes = $"Fatura: {invoice.InvoiceNumber}",
                CreatedAt = DateTime.UtcNow
            };
            stockMovement.Validate();
            await _stockMovementRepository.AddAsync(stockMovement);

            var product = item.Product
                ?? throw new InvalidOperationException($"Stok düşümü için ürün bulunamadı: {item.ProductCode}");

            // Kısmi faturada kalan rezervasyonu serbest bırak — aksi halde stok kalıcı kilitlenir.
            // ProductId basina YALNIZCA BIR KEZ release et: invoice'taki tum satirlarin
            // toplami ile orijinal rezervasyonun farkini hesapla. Aksi halde ayni
            // urun farkli satirlarda ise her satirda release tekrar denenir ve
            // ikinci iterasyon "Rezerve miktar yetersiz" hatasiyla transaction'i bozar.
            if (orderQuantitiesByProduct != null
                && releasedReservationProducts.Add(item.ProductId)
                && orderQuantitiesByProduct.TryGetValue(item.ProductId, out var reservedQty)
                && invoiceQuantitiesByProduct.TryGetValue(item.ProductId, out var invoicedQty)
                && reservedQty > invoicedQty)
            {
                var leftover = reservedQty - invoicedQty;
                product.ReleaseReservation(invoice.WarehouseId.Value, leftover,
                    $"Kısmi fatura kalan rezervasyonu: {invoice.InvoiceNumber}");
            }

            product.IssueStock(invoice.WarehouseId.Value, item.Quantity,
                $"Satış faturası: {invoice.InvoiceNumber}", consumeReservation: consumeReservation);
            await _productRepository.UpdateAsync(product);
        }

        // Fatura KESİLDİĞİNDE bağlı sipariş Invoiced'a geçer (durum makinesi:
        // sipariş yalnızca burada Confirmed→Invoiced olur, fatura oluşturulurken değil).
        if (order != null)
        {
            order.MarkAsInvoiced();
            await _orderRepository.UpdateAsync(order);
        }

        await _invoiceRepository.UpdateAsync(invoice);
    }

    public async Task CancelInvoiceAsync(int id)
    {
        // Atomic: status + stok iadeleri + return movement'ları + sipariş geri-dönüşü tek transaction.
        await _unitOfWork.BeginTransactionAsync();
        try
        {
            // EŞZ-04: ürünler fatura okunmadan önce kilitlenir; iade, güncel stok satırına yazılır.
            await _productRepository.LockForStockUpdateAsync(await _invoiceRepository.GetItemProductIdsAsync(id));
            var invoice = await _invoiceRepository.GetByIdWithItemsAsync(id)
                ?? throw new InvalidOperationException("Fatura bulunamadı.");

            // Entity guard: yalnızca Issued faturalar iptal edilebilir.
            // Bu çağrı atılırsa stoğa dokunulmadan exception fırlar (idempotent davranış).
            invoice.Cancel();

            // Re-reserve adımında AYNI ürün aggregate örneklerine ihtiyaç var (iade edilen
            // stoğun üzerine rezervasyon kurulmalı). ProductId başına tek tracked örnek ve
            // fatura miktarı tut.
            var productsById = new Dictionary<int, Product>();
            var invoiceQtyByProduct = new Dictionary<int, decimal>();

            // Issued faturada stok düşülmüş olduğu için iadesi gerekiyor.
            // WarehouseId yoksa stok hareketi de oluşturulmamıştır → iade yapılmaz.
            if (invoice.WarehouseId.HasValue)
            {
                foreach (var item in invoice.Items)
                {
                    // Item.Product navigation property repository'de yüklendi (N+1 fix).
                    var product = item.Product
                        ?? throw new InvalidOperationException($"Stok iadesi için ürün bulunamadı: {item.ProductCode}");

                    productsById[item.ProductId] = product;
                    invoiceQtyByProduct[item.ProductId] =
                        invoiceQtyByProduct.GetValueOrDefault(item.ProductId) + item.Quantity;

                    product.ReceiveStock(invoice.WarehouseId.Value, item.Quantity,
                        $"Fatura iptali: {invoice.InvoiceNumber}");
                    await _productRepository.UpdateAsync(product);

                    var stockMovement = new StockMovement
                    {
                        ProductId = item.ProductId,
                        WarehouseId = invoice.WarehouseId.Value,
                        MovementType = MovementType.Return,
                        Quantity = item.Quantity,
                        Date = DateTime.UtcNow,
                        UserId = invoice.CreatedByUserId,
                        Notes = $"Fatura iptali: {invoice.InvoiceNumber}",
                        CreatedAt = DateTime.UtcNow
                    };
                    stockMovement.Validate();
                    await _stockMovementRepository.AddAsync(stockMovement);
                }
            }

            // Bağlı sipariş Invoiced ise: aynı transaction'da Confirmed'e döndür ve
            // rezervasyonu yeniden kur. Fatura kesilirken ConsumeReservation rezervasyonu
            // tüketmişti (Quantity + Reserved düştü); iptalde ReceiveStock Quantity'yi SERBEST
            // olarak geri ekledi (Reserved'a dokunmadı). "Confirmed sipariş = aktif rezervasyon"
            // invariant'ını korumak için, iade edilen aynı ürün örnekleri üzerinde fatura
            // miktarı kadar yeniden rezerve ediyoruz; böylece sipariş tekrar faturalanabilir.
            if (invoice.SalesOrderId.HasValue)
            {
                var order = await _orderRepository.GetByIdWithItemsAsync(invoice.SalesOrderId.Value);
                if (order != null && order.Status == OrderStatus.Invoiced)
                {
                    order.RevertToConfirmed();

                    if (invoice.WarehouseId.HasValue && order.WarehouseId.HasValue
                        && order.WarehouseId.Value == invoice.WarehouseId.Value)
                    {
                        foreach (var (productId, qty) in invoiceQtyByProduct)
                        {
                            var product = productsById[productId];
                            product.ReserveStock(order.WarehouseId.Value, qty,
                                $"Fatura iptali geri-rezervasyonu: {invoice.InvoiceNumber}");
                            await _productRepository.UpdateAsync(product);
                        }
                    }

                    await _orderRepository.UpdateAsync(order);
                }
            }

            await _invoiceRepository.UpdateAsync(invoice);
            await _unitOfWork.SaveChangesAsync();
            await _unitOfWork.CommitTransactionAsync();
        }
        catch
        {
            await _unitOfWork.RollbackTransactionAsync();
            throw;
        }
    }

    /// <summary>
    /// Yalnızca taslak (Draft) faturayı siler. Draft fatura henüz hiçbir stok/rezervasyon
    /// hareketi yapmadığından (Issue çağrılmamıştır) stok muhasebesine dokunulmaz; sipariş
    /// Confirmed durumda kaldığı için silme sonrası tekrar faturalanabilir. Bu, siparişten
    /// yanlış kesilen Draft faturanın güvenle geri alınmasını sağlar (eski çıkmazın çözümü).
    /// </summary>
    public async Task DeleteInvoiceAsync(int id)
    {
        var invoice = await _invoiceRepository.GetByIdWithItemsAsync(id)
            ?? throw new InvalidOperationException("Fatura bulunamadı.");

        if (invoice.Status != InvoiceStatus.Draft)
            throw new InvalidOperationException("Sadece taslak faturalar silinebilir.");

        _invoiceRepository.Delete(invoice);
        await _unitOfWork.SaveChangesAsync();
    }

    /// <summary>
    /// DueDate iş kuralları:
    /// - 2000 öncesi tarih kabul edilmez.
    /// - Geçmiş tarih reddedilir — kullanıcı saat dilimine göre (TR/+3) bugün karşılaştırılır,
    ///   böylece UTC'nin sabaha geçmesi ile gece 3 saatlik yanlış red penceresi oluşmaz.
    /// </summary>
    private static void ValidateDueDate(DateTime? dueDate)
    {
        if (!dueDate.HasValue) return;

        if (dueDate.Value < new DateTime(2000, 1, 1))
            throw new InvalidOperationException("Geçersiz vade tarihi.");

        // Yerel zon: TR Standard Time (UTC+3, DST yok). Linux/macOS uyumu için fallback.
        TimeZoneInfo trZone;
        try
        {
            trZone = TimeZoneInfo.FindSystemTimeZoneById("Turkey Standard Time");
        }
        catch (TimeZoneNotFoundException)
        {
            trZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
        }

        var todayLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, trZone).Date;

        if (dueDate.Value.Date < todayLocal)
            throw new InvalidOperationException("Vade tarihi geçmiş bir tarih olamaz.");
    }
}
