namespace EstokDemo.Core.Entities;

public enum CustomerType
{
    Individual = 1,
    Corporate = 2
}

public class Customer
{
    public int Id { get; set; }
    public CustomerType Type { get; set; } = CustomerType.Individual;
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
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    // İyimser kilit (FON-15): iki kullanıcı aynı müşteriyi düzenlerse ikincisi 409 alır.
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    // e-Fatura
    public bool? IsEInvoicePayer { get; set; }
    public string? EInvoiceAlias { get; set; }
    public DateTime? EInvoicePayerCheckedAt { get; set; }

    // Navigation properties
    public ICollection<SalesOrder> SalesOrders { get; set; } = new List<SalesOrder>();
    public ICollection<Invoice> Invoices { get; set; } = new List<Invoice>();

    public string DisplayName => Type == CustomerType.Corporate && !string.IsNullOrEmpty(CompanyName)
        ? CompanyName
        : Name;
}
