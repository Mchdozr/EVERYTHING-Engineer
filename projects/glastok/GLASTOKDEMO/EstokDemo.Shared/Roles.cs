namespace EstokDemo.Shared;

/// <summary>
/// Authorization rol isimleri için tek nokta. UserRole enum'unun ToString'i ile uyumlu.
/// const string olduğu için [Authorize(Roles = ...)] attribute'unda kullanılabilir.
/// </summary>
public static class Roles
{
    public const string Admin = "Admin";
    public const string User = "User";
    public const string Sales = "Sales";
    public const string SeniorSales = "SeniorSales";
    public const string Warehouse = "Warehouse";
    public const string SeniorWarehouse = "SeniorWarehouse";
}
