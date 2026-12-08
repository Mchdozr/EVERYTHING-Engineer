using EstokDemo.Application.DTOs;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Exceptions;
using EstokDemo.Infrastructure.Auditing;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.Infrastructure.Services;

/// <summary>
/// GÜV-17 (KVKK md. 11 / md. 7): müşteri bazında kişisel veri dışa aktarma ve anonimleştirme.
/// Kesilmiş faturası olan müşterinin kimlik/adres bilgileri vergi mevzuatı (VUK saklama
/// yükümlülüğü) gereği silinmez; bu durumda yalnızca pasifleştirme yapılabilir.
/// </summary>
public sealed class CustomerPrivacyService
{
    private readonly ApplicationDbContext _context;
    private readonly IAuditActor _actor;

    public CustomerPrivacyService(ApplicationDbContext context, IAuditActor actor)
    {
        _context = context;
        _actor = actor;
    }

    /// <summary>Müşterinin sistemde işlenen kişisel verileri (başvuru sahibine verilecek JSON).</summary>
    public async Task<object> ExportAsync(int customerId, CancellationToken cancellationToken)
    {
        var customer = await _context.Customers.AsNoTracking()
                .SingleOrDefaultAsync(c => c.Id == customerId, cancellationToken)
            ?? throw new NotFoundException("Müşteri", customerId);

        var company = await _context.CompanyProfiles.AsNoTracking()
            .Select(p => new { Unvan = p.CompanyTitle, VergiNo = p.TaxNumber })
            .FirstOrDefaultAsync(cancellationToken);

        var orders = await _context.SalesOrders.AsNoTracking()
            .Where(o => o.CustomerId == customerId)
            .OrderBy(o => o.Id)
            .Select(o => new
            {
                SiparisNo = o.OrderNumber,
                Tarih = o.CreatedAt,
                Durum = o.Status.ToString(),
                TeslimatAdresi = o.DeliveryAddress,
                Notlar = o.Notes,
                Toplam = o.GrandTotal,
                Kalemler = o.Items.Select(i => new { Urun = i.ProductName, Miktar = i.Quantity, BirimFiyat = i.UnitPrice })
            })
            .ToListAsync(cancellationToken);

        var invoiceRows = await _context.Invoices.AsNoTracking()
            .Where(i => i.CustomerId == customerId)
            .OrderBy(i => i.Id)
            .Select(i => new { i.InvoiceNumber, i.IssueDate, i.Status, i.Type, i.GrandTotal, i.Notes, i.BuyerSnapshotJson })
            .ToListAsync(cancellationToken);
        var invoices = invoiceRows.Select(i => new
        {
            FaturaNo = i.InvoiceNumber,
            Tarih = i.IssueDate,
            Durum = i.Status.ToString(),
            Tur = i.Type.ToString(),
            Toplam = i.GrandTotal,
            Notlar = i.Notes,
            // FON-13: faturaya kesim anında yazılan alıcı bilgisi.
            FaturadakiAliciBilgisi = InvoicePartyDto.FromSnapshotJson(i.BuyerSnapshotJson)
        }).ToList();

        var history = await _context.AuditLogs.AsNoTracking()
            .Where(a => a.EntityType == nameof(Customer) && a.EntityId == customerId)
            .OrderBy(a => a.Timestamp)
            .Select(a => new { Tarih = a.Timestamp, Islem = a.ActionType.ToString(), Kullanici = a.Username, Ayrinti = a.Details })
            .ToListAsync(cancellationToken);

        // Dışa aktarmanın kendisi de kayıt altına alınır (kim, ne zaman).
        await WriteAuditAsync(AuditActionType.Export, customer, "Kişisel veri dışa aktarıldı (KVKK)", cancellationToken);

        return new
        {
            OlusturmaTarihi = DateTime.UtcNow,
            VeriSorumlusu = company,
            Musteri = new
            {
                customer.Id,
                Tur = customer.Type.ToString(),
                Ad = customer.Name,
                FirmaAdi = customer.CompanyName,
                VergiVeyaTcKimlikNo = customer.TaxNumber,
                VergiDairesi = customer.TaxOffice,
                Telefon = customer.Phone,
                Eposta = customer.Email,
                Adres = customer.Address,
                Il = customer.City,
                Ilce = customer.District,
                PostaKodu = customer.PostalCode,
                Notlar = customer.Notes,
                Aktif = customer.IsActive,
                EFaturaMukellefi = customer.IsEInvoicePayer,
                EFaturaEtiketi = customer.EInvoiceAlias,
                KayitTarihi = customer.CreatedAt,
                GuncellemeTarihi = customer.UpdatedAt
            },
            Siparisler = orders,
            Faturalar = invoices,
            KayitDegisiklikleri = history
        };
    }

    /// <summary>
    /// Kişisel verileri geri döndürülemez biçimde siler (ad, iletişim, adres, vergi no, notlar ve
    /// siparişlerdeki teslimat adresleri). Kesilmiş faturası varsa reddedilir.
    /// </summary>
    public async Task AnonymizeAsync(int customerId, CancellationToken cancellationToken)
    {
        var customer = await _context.Customers.SingleOrDefaultAsync(c => c.Id == customerId, cancellationToken)
            ?? throw new NotFoundException("Müşteri", customerId);

        if (await _context.Invoices.AnyAsync(
                i => i.CustomerId == customerId && i.Status == InvoiceStatus.Issued, cancellationToken))
        {
            throw new ValidationException(
                "Kesilmiş faturası olan müşterinin kimlik ve adres bilgileri vergi mevzuatı gereği saklanmalıdır; " +
                "anonimleştirilemez. Müşteriyi pasifleştirebilirsiniz.");
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        // Geçmiş kayıtlardaki ad geçişleri: bildirim metinleri, bekleyen Telegram mesajları ve
        // denetim kaydı açıklamaları. Çok kısa adlar başka kelimelerin içinde geçebileceği için atlanır.
        var anonymous = $"Anonim Müşteri #{customer.Id}";
        foreach (var name in new[] { customer.Name, customer.CompanyName }
                     .Where(n => !string.IsNullOrWhiteSpace(n) && n!.Trim().Length >= 3)
                     .Select(n => n!.Trim())
                     .Distinct())
        {
            await _context.Notifications
                .Where(n => n.Title.Contains(name) || n.Message.Contains(name))
                .ExecuteUpdateAsync(set => set
                    .SetProperty(n => n.Title, n => n.Title.Replace(name, anonymous))
                    .SetProperty(n => n.Message, n => n.Message.Replace(name, anonymous)), cancellationToken);
            await _context.TelegramOutbox
                .Where(m => m.Message.Contains(name))
                .ExecuteUpdateAsync(set => set.SetProperty(m => m.Message, m => m.Message.Replace(name, anonymous)),
                    cancellationToken);
        }
        await _context.AuditLogs
            .Where(a => a.EntityType == nameof(Customer) && a.EntityId == customerId)
            .ExecuteUpdateAsync(set => set.SetProperty(a => a.EntityDescription, $"Müşteri #{customerId}"),
                cancellationToken);

        customer.Name = anonymous;
        customer.CompanyName = null;
        customer.TaxNumber = null;
        customer.TaxOffice = null;
        customer.Phone = null;
        customer.Email = null;
        customer.Address = null;
        customer.City = null;
        customer.District = null;
        customer.PostalCode = null;
        customer.Notes = null;
        customer.EInvoiceAlias = null;
        customer.IsEInvoicePayer = null;
        customer.EInvoicePayerCheckedAt = null;
        customer.IsActive = false;
        customer.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync(cancellationToken);

        await _context.SalesOrders
            .Where(o => o.CustomerId == customerId)
            .ExecuteUpdateAsync(set => set
                .SetProperty(o => o.DeliveryAddress, (string?)null)
                .SetProperty(o => o.Notes, (string?)null), cancellationToken);
        // Kesilmiş fatura yok (yukarıda reddedilir); taslak/iptal faturalardaki not ve alıcı kopyası silinir.
        await _context.Invoices
            .Where(i => i.CustomerId == customerId)
            .ExecuteUpdateAsync(set => set
                .SetProperty(i => i.Notes, (string?)null)
                .SetProperty(i => i.BuyerSnapshotJson, (string?)null), cancellationToken);

        await WriteAuditAsync(AuditActionType.Delete, customer, "Kişisel veriler anonimleştirildi (KVKK)", cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task WriteAuditAsync(
        AuditActionType action,
        Customer customer,
        string reason,
        CancellationToken cancellationToken)
    {
        var actor = _actor.Current;
        _context.AuditLogs.Add(new AuditLog
        {
            ActionType = action,
            EntityType = nameof(Customer),
            EntityId = customer.Id,
            EntityDescription = $"Müşteri #{customer.Id}",
            Reason = reason,
            Username = actor.Username,
            UserId = actor.UserId,
            IpAddress = actor.IpAddress,
            Timestamp = DateTime.UtcNow
        });
        await _context.SaveChangesAsync(cancellationToken);
    }
}
