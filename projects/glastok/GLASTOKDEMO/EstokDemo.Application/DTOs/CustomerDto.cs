using System.ComponentModel.DataAnnotations;

namespace EstokDemo.Application.DTOs;

public class CustomerDto
{
    public int Id { get; set; }
    public int Type { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? CompanyName { get; set; }
    public string? TaxNumber { get; set; }
    public string? TaxOffice { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public string? City { get; set; }
    public string? District { get; set; }
    public string? PostalCode { get; set; }
    public string? Notes { get; set; }
    public bool IsActive { get; set; }
    /// <summary>Kaydın sürümü; düzenleme formu güncellemede geri gönderir (FON-15).</summary>
    public byte[]? RowVersion { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public bool? IsEInvoicePayer { get; set; }
    public string? EInvoiceAlias { get; set; }
    public DateTime? EInvoicePayerCheckedAt { get; set; }
}

public class CreateCustomerDto
{
    [Required(ErrorMessage = "Lütfen müşteri tipini seçin (Bireysel veya Kurumsal)")]
    public int Type { get; set; } = 1;

    [Required(ErrorMessage = "Lütfen müşterinin adını veya unvanını girin")]
    [StringLength(200, ErrorMessage = "Ad / unvan en fazla 200 karakter olabilir")]
    public string Name { get; set; } = string.Empty;

    [StringLength(300, ErrorMessage = "Firma adı en fazla 300 karakter olabilir")]
    public string? CompanyName { get; set; }

    [StringLength(20, ErrorMessage = "Vergi / TC numarası en fazla 20 karakter olabilir")]
    public string? TaxNumber { get; set; }

    [StringLength(100, ErrorMessage = "Vergi dairesi en fazla 100 karakter olabilir")]
    public string? TaxOffice { get; set; }

    [StringLength(20, ErrorMessage = "Telefon numarası en fazla 20 karakter olabilir")]
    public string? Phone { get; set; }

    [EmailAddress(ErrorMessage = "E-posta formatı: ornek@firma.com")]
    [StringLength(200, ErrorMessage = "E-posta en fazla 200 karakter olabilir")]
    public string? Email { get; set; }

    [StringLength(500)]
    public string? Address { get; set; }

    [StringLength(100)]
    public string? City { get; set; }

    [StringLength(100)]
    public string? District { get; set; }

    [StringLength(10)]
    public string? PostalCode { get; set; }

    [StringLength(1000)]
    public string? Notes { get; set; }
}

public class UpdateCustomerDto : CreateCustomerDto
{
    // IsActive intentionally not exposed on update — activation/deactivation must
    // route through DeleteCustomerAsync (gated by CanDeleteCustomers) so edit-only
    // users cannot soft-delete or resurrect customers (mass-assignment defense).

    /// <summary>
    /// FON-15: formun açıldığı andaki <see cref="CustomerDto.RowVersion"/>. Verilirse ve kayıt arada
    /// değiştiyse güncelleme 409 ile reddedilir.
    /// </summary>
    public byte[]? RowVersion { get; set; }
}
