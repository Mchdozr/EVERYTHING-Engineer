using System.Text.Json;
using EstokDemo.Core.Entities;
using EstokDemo.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace EstokDemo.API.Services;

public interface IDemoDataSeeder
{
    Task SeedAsync();
}

/// <summary>
/// ~2 yıllık işletilmiş demo veri. Ürünler ledarabul.com vitrininden gelir.
/// Idempotent: ürün varsa atlanır. Demo personel şifresi: DemoUser123!
/// </summary>
public class DemoDataSeeder : IDemoDataSeeder
{
    public const string DemoStaffPassword = "DemoUser123!";
    private static readonly DateTime Epoch = new(2024, 10, 1, 8, 0, 0, DateTimeKind.Utc);

    private readonly ApplicationDbContext _context;
    private readonly ILogger<DemoDataSeeder> _logger;

    public DemoDataSeeder(ApplicationDbContext context, ILogger<DemoDataSeeder> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task SeedAsync()
    {
        try
        {
            var forceReseed = string.Equals(
                Environment.GetEnvironmentVariable("FORCE_DEMO_RESEED"),
                "true",
                StringComparison.OrdinalIgnoreCase);

            if (forceReseed)
            {
                _logger.LogWarning("FORCE_DEMO_RESEED=true — mevcut demo veriler siliniyor...");
                await WipeBusinessDataAsync();
            }
            else if (await _context.Products.AnyAsync())
            {
                _logger.LogInformation("Demo veriler zaten mevcut, seed atlanıyor.");
                return;
            }

            _logger.LogInformation("Yıllık demo veriler oluşturuluyor...");
            var rng = new Random(20260901);

            await SeedCompanyAsync();
            var staff = await SeedUsersAsync();
            var admin = staff.First(u => u.Username == "admin");
            var warehouses = await SeedWarehousesAsync();
            var categories = await GetOrCreateCategoriesAsync();
            var products = await SeedProductsAsync(categories);
            await SeedStockLevelsAsync(products, warehouses);
            var customers = await SeedCustomersAsync();
            await SeedYearOfOperationsAsync(products, warehouses, customers, staff, admin, rng);
            await SeedAuditLogsAsync(products, customers, staff, admin);
            await SeedNotificationsAsync(products, admin);

            _logger.LogInformation("Yıllık demo veriler başarıyla oluşturuldu.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Demo veri seed işlemi sırasında hata oluştu.");
            throw;
        }
    }

    private async Task WipeBusinessDataAsync()
    {
        // FK sırası — admin kullanıcı korunur
        await _context.Database.ExecuteSqlRawAsync("""
            DELETE FROM NotificationReads;
            DELETE FROM Notifications;
            DELETE FROM EInvoiceAuditLogs;
            DELETE FROM EInvoiceOutbox;
            DELETE FROM InvoiceItems;
            DELETE FROM Invoices;
            DELETE FROM SalesOrderItems;
            DELETE FROM SalesOrders;
            DELETE FROM StockMovements;
            DELETE FROM StockLevels;
            DELETE FROM AuditLogs;
            DELETE FROM RefreshTokens;
            DELETE FROM Customers;
            DELETE FROM Products;
            DELETE FROM Warehouses;
            DELETE FROM CompanyProfiles;
            DELETE FROM Users WHERE Username <> 'admin';
            """);
        // Kategoriler migration HasData ile gelebilir; ekstra eklenenleri bırakıp ürün bağımlılığını temizledik.
        await _context.SaveChangesAsync();
        _context.ChangeTracker.Clear();
    }

    private async Task SeedCompanyAsync()
    {
        if (await _context.CompanyProfiles.AnyAsync())
            return;

        _context.CompanyProfiles.Add(new CompanyProfile
        {
            TaxNumber = "1234567890",
            CompanyTitle = "Ledarabul Led Ekran Ticaret A.Ş.",
            TaxOffice = "Tuzla",
            StreetName = "Organize Sanayi 7. Cadde",
            BuildingNumber = "14",
            CitySubdivision = "Tuzla",
            City = "İstanbul",
            PostalZone = "34956",
            Country = "Türkiye",
            EInvoiceIntegrator = "Mock",
            SenderAlias = "urn:mail:glastokdemopk",
            InvoiceSeriesPrefix = "GLS",
            IsActive = true,
            CreatedAt = Epoch
        });
        await _context.SaveChangesAsync();
    }

    private async Task<List<User>> SeedUsersAsync()
    {
        var hash = BCrypt.Net.BCrypt.HashPassword(DemoStaffPassword);
        var admin = await _context.Users.FirstOrDefaultAsync(u => u.Username == "admin");
        if (admin == null)
        {
            admin = new User
            {
                Username = "admin",
                Email = "admin@estokdemo.com",
                PasswordHash = hash,
                Role = UserRole.Admin,
                IsActive = true,
                CreatedAt = Epoch,
                LastLoginAt = DateTime.UtcNow.AddHours(-2)
            };
            _context.Users.Add(admin);
            await _context.SaveChangesAsync();
        }

        var specs = new (string User, string Email, string Phone, UserRole Role, UserPermissions Perms, int DaysAgo)[]
        {
            ("mehmet.satis", "mehmet.satis@glastok.com", "05321234501", UserRole.Sales, UserPermissions.SalesTeam(), 1),
            ("selin.satis", "selin.satis@glastok.com", "05321234502", UserRole.SeniorSales, UserPermissions.SeniorSalesTeam(), 0),
            ("ahmet.depo", "ahmet.depo@glastok.com", "05321234503", UserRole.Warehouse, UserPermissions.WarehouseTeam(), 1),
            ("elif.depo", "elif.depo@glastok.com", "05321234504", UserRole.SeniorWarehouse, UserPermissions.SeniorWarehouseTeam(), 3),
            ("ayse.muhasebe", "ayse.muhasebe@glastok.com", "05321234505", UserRole.User, AccountingPerms(), 5),
        };

        foreach (var s in specs)
        {
            if (await _context.Users.AnyAsync(u => u.Username == s.User))
                continue;
            var u = new User
            {
                Username = s.User,
                Email = s.Email,
                Phone = s.Phone,
                PasswordHash = hash,
                Role = s.Role,
                IsActive = true,
                CreatedAt = Epoch.AddDays(rngDays(s.User)),
                LastLoginAt = DateTime.UtcNow.AddDays(-s.DaysAgo).AddHours(-s.User.Length % 8),
                CreatedById = admin.Id
            };
            u.SetPermissions(s.Perms);
            _context.Users.Add(u);
        }
        await _context.SaveChangesAsync();
        return await _context.Users.ToListAsync();

        static int rngDays(string key) => Math.Abs(key.GetHashCode()) % 40;
    }

    private static UserPermissions AccountingPerms() => new()
    {
        CanViewDashboard = true,
        CanViewProducts = true,
        CanViewReports = true,
        CanViewInvoices = true,
        CanViewCustomers = true,
        CanExportReports = true,
        CanViewNotifications = true,
        CanUseGlobalSearch = true,
        CanViewSettingsProfile = true
    };

    private async Task<List<Warehouse>> SeedWarehousesAsync()
    {
        var defs = new (string Code, string Name, string Address, int Offset)[]
        {
            ("DEPO-001", "İstanbul Tuzla Ana Depo", "Aydınlı Mah. Organize Sanayi 7. Cad. No:14, Tuzla / İstanbul 34956", 0),
            ("DEPO-002", "Ankara Ostim Şube Deposu", "Ostim OSB 100. Yıl Bulvarı No:99, Yenimahalle / Ankara 06374", 12),
            ("DEPO-003", "İstanbul Esenyurt E-Ticaret Deposu", "Kıraç Mah. Hadımköy Yolu Cad. No:48, Esenyurt / İstanbul 34522", 28),
            ("DEPO-004", "İzmir Pınarbaşı Bölge Deposu", "Pınarbaşı Mah. Kemalpaşa Cad. No:221, Bornova / İzmir 35060", 60),
            ("DEPO-005", "Bursa OSB Sevkiyat Deposu", "Nilüfer OSB 15. Cad. No:7, Nilüfer / Bursa 16140", 90),
        };

        foreach (var d in defs)
        {
            if (await _context.Warehouses.AnyAsync(w => w.Code == d.Code))
                continue;
            _context.Warehouses.Add(new Warehouse
            {
                Code = d.Code,
                Name = d.Name,
                Address = d.Address,
                IsActive = true,
                CreatedAt = Epoch.AddDays(d.Offset)
            });
        }
        await _context.SaveChangesAsync();
        return await _context.Warehouses.ToListAsync();
    }

    private async Task<List<Category>> GetOrCreateCategoriesAsync()
    {
        var extra = new (string Name, string Desc)[]
        {
            ("Elektronik", "Elektronik ürünler"),
            ("Gıda", "Gıda ürünleri"),
            ("Giyim", "Giyim ürünleri"),
            ("Ev & Yaşam", "Ev ve yaşam ürünleri"),
            ("Ofis", "Ofis ve kırtasiye"),
            ("Temizlik", "Temizlik ve hijyen"),
        };

        var existing = await _context.Categories.ToListAsync();
        foreach (var (name, desc) in extra)
        {
            if (existing.Any(c => c.Name == name || (name == "Gıda" && c.Name == "Gida")))
                continue;
            var cat = new Category { Name = name, Description = desc, IsActive = true, CreatedAt = Epoch };
            _context.Categories.Add(cat);
            existing.Add(cat);
        }
        await _context.SaveChangesAsync();
        return await _context.Categories.ToListAsync();
    }

    private async Task<List<Product>> SeedProductsAsync(List<Category> categories)
    {
        Category Cat(params string[] names) =>
            categories.First(c => names.Contains(c.Name));

        var catalog = LoadLedarabulCatalog();
        var byName = categories.ToDictionary(c => c.Name, c => c, StringComparer.OrdinalIgnoreCase);
        foreach (var item in catalog.Select(p => p.Category).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (byName.ContainsKey(item))
                continue;
            var created = new Category
            {
                Name = item,
                Description = item + " — ledarabul.com",
                IsActive = true,
                CreatedAt = Epoch
            };
            _context.Categories.Add(created);
            byName[item] = created;
        }
        await _context.SaveChangesAsync();

        var usedCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var products = new List<Product>();
        for (var i = 0; i < catalog.Count; i++)
        {
            var item = catalog[i];
            var code = string.IsNullOrWhiteSpace(item.Sku) ? $"LDR-{item.Id:D5}" : item.Sku.Trim();
            if (code.Length > 50)
                code = code[..50];
            if (!usedCodes.Add(code))
                code = $"LDR-{item.Id:D5}";
            var category = byName[item.Category];
            var price = item.Price < 0 ? 0 : item.Price;
            var min = price >= 20000 ? 2 : price >= 2000 ? 4 : 10;
            products.Add(CreateProduct(
                code,
                item.Name,
                string.IsNullOrWhiteSpace(item.Description) ? item.Name : item.Description,
                $"869{item.Id:D10}",
                category.Id,
                price,
                min,
                Epoch.AddDays(i % 40)));
        }

        _ = Cat("Elektronik", "Gıda", "Gida", "Giyim");
        _context.Products.AddRange(products);
        await _context.SaveChangesAsync();
        _logger.LogInformation("{Count} ledarabul ürünü oluşturuldu.", products.Count);
        return products;
    }

    private static List<LedarabulCatalogItem> LoadLedarabulCatalog()
    {
        var assembly = typeof(DemoDataSeeder).Assembly;
        var resourceName = assembly.GetManifestResourceNames()
            .Single(name => name.EndsWith("ledarabul-products.json", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException("ledarabul ürün kataloğu bulunamadı.");
        return JsonSerializer.Deserialize<List<LedarabulCatalogItem>>(stream, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        }) ?? throw new InvalidOperationException("ledarabul ürün kataloğu okunamadı.");
    }

    private sealed class LedarabulCatalogItem
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Sku { get; set; }
        public string? Description { get; set; }
        public decimal Price { get; set; }
        public string Category { get; set; } = "Led Ekranlar";
    }

    private static Product CreateProduct(string code, string name, string description, string barcode, int categoryId, decimal price, int minStock, DateTime createdAt)
    {
        return new Product
        {
            Code = code,
            Name = name,
            Description = description,
            Barcode = barcode,
            CategoryId = categoryId,
            UnitPrice = EstokDemo.Core.Domain.ValueObjects.Money.CreateTurkishLira(price),
            MinStockLevel = minStock,
            StockQuantity = 0,
            IsActive = true,
            CreatedAt = createdAt
        };
    }

    private async Task SeedStockLevelsAsync(List<Product> products, List<Warehouse> warehouses)
    {
        var rng = new Random(77);
        var levels = new List<StockLevel>();
        foreach (var p in products)
        {
            foreach (var w in warehouses)
            {
                var qty = 8 + rng.Next(0, 180);
                if (w.Code == "DEPO-005" && rng.Next(3) == 0)
                    qty = rng.Next(2, 12);
                levels.Add(StockLevel.Create(p.Id, w.Id, qty));
            }
        }
        _context.Set<StockLevel>().AddRange(levels);
        await _context.SaveChangesAsync();

        foreach (var p in products)
            p.StockQuantity = levels.Where(l => l.ProductId == p.Id).Sum(l => l.Quantity);
        await _context.SaveChangesAsync();
    }

    private async Task<List<Customer>> SeedCustomersAsync()
    {
        var rows = new List<Customer>
        {
            Corp("Mehmet Yılmaz", "Yılmaz Elektronik A.Ş.", "1111111111", "Büyük Mükellefler", "02121234567", "info@yilmazelektronik.com", "Maslak Mah. Büyükdere Cad. No:128", "İstanbul", "Sarıyer", "34398", true, 350),
            Corp("Ayşe Kaya", "Kaya Gıda San. Tic. Ltd. Şti.", "2222222222", "Ostim", "03124567890", "satis@kayagida.com.tr", "Ostim OSB 1. Cad. No:45", "Ankara", "Yenimahalle", "06370", true, 340),
            Corp("Ali Demir", "Demir Tekstil Ltd. Şti.", "3333333333", "Nilüfer", "02242345678", "ali@demirtekstil.com", "OSB 3. Cad. No:78", "Bursa", "Nilüfer", "16140", false, 330),
            Ind("Fatma Çelik", "05321112233", "fatma.celik@gmail.com", "Bağdat Cad. No:234/5", "İstanbul", "Kadıköy", "34728", 320),
            Corp("Hasan Öztürk", "Öztürk Bilişim A.Ş.", "4444444444", "Konak", "02323456789", "hasan@ozturkbilisim.com", "Alsancak Mah. 1469 Sk. No:12", "İzmir", "Konak", "35220", true, 310),
            Ind("Zeynep Arslan", "05449876543", "zeynep.arslan@outlook.com", "Tunalı Hilmi Cad. No:89", "Ankara", "Çankaya", "06680", 300),
            Corp("Mustafa Şahin", "Şahin Market Zinciri A.Ş.", "5555555555", "Ümraniye", "02164567891", "tedarik@sahinmarket.com.tr", "Alemdağ Cad. No:56", "İstanbul", "Ümraniye", "34764", true, 290),
            Ind("Elif Yıldız", "05557778899", "elif.yildiz@gmail.com", "Kültür Mah. Atatürk Cad. No:34", "Antalya", "Muratpaşa", "07040", 280),
            Corp("Emre Koç", "Koç Yapı Malzemeleri Ltd. Şti.", "6666666666", "Selçuklu", "03325678901", "emre@kocyapi.com", "Sanayi Sitesi B Blok No:12", "Konya", "Selçuklu", "42060", false, 270),
            Corp("Selin Aydın", "Aydın Medikal A.Ş.", "7777777777", "Çukurova", "03226789012", "selin@aydinmedikal.com.tr", "Seyhan Cad. No:123", "Adana", "Çukurova", "01170", true, 260),
            Corp("Burak Aksoy", "Aksoy Lojistik A.Ş.", "8888888888", "Gebze", "02623445566", "burak@aksoylojistik.com", "Dilovası OSB 4. Cad. No:9", "Kocaeli", "Gebze", "41455", true, 240),
            Corp("Deniz Kara", "Kara Ofis Sistemleri Ltd.", "9999999999", "Şişli", "02122446688", "deniz@karaofis.com", "Halaskargazi Cad. No:67", "İstanbul", "Şişli", "34371", false, 220),
            Ind("Onur Polat", "05336667788", "onur.polat@hotmail.com", "Ataköy 7-8. Kısım, D-100 yanı", "İstanbul", "Bakırköy", "34158", 200),
            Corp("Gizem Er", "Er Temizlik Ürünleri A.Ş.", "1010101010", "Gaziemir", "02322551100", "gizem@ertemizlik.com", "Akçay Cad. No:210", "İzmir", "Gaziemir", "35410", true, 180),
            Corp("Serkan Uçar", "Uçar Perakende Ltd. Şti.", "1212121212", "Osmangazi", "02242223344", "serkan@ucarperakende.com", "Fevzi Çakmak Cad. No:18", "Bursa", "Osmangazi", "16050", false, 160),
            Ind("Melis Tan", "05441112200", "melis.tan@gmail.com", "İstiklal Cad. No:12/4", "İstanbul", "Beyoğlu", "34430", 140),
            Corp("Cem Yalçın", "Yalçın Otelcilik A.Ş.", "1313131313", "Muratpaşa", "02423221100", "cem@yalcinotel.com", "Lara Cad. No:88", "Antalya", "Muratpaşa", "07100", true, 120),
            Corp("Pınar Güneş", "Güneş Eczane Zinciri", "1414141414", "Çankaya", "03124112233", "pinar@gunesecza.com", "Kızılay Mah. Atatürk Bulvarı No:40", "Ankara", "Çankaya", "06420", true, 90),
            Ind("Kaan Demirtaş", "05051112233", "kaan.demirtas@yahoo.com", "Karşıyaka Mah. 168. Sk. No:5", "İzmir", "Karşıyaka", "35600", 60),
            Corp("İrem Sarı", "Sarı Ev Yaşam Ltd.", "1515151515", "Ataşehir", "02165554433", "irem@sarievyasam.com", "Barbaros Mah. Halk Cad. No:22", "İstanbul", "Ataşehir", "34746", false, 30),
        };

        _context.Customers.AddRange(rows);
        await _context.SaveChangesAsync();
        return rows;

        Customer Corp(string name, string company, string tax, string office, string phone, string email, string addr, string city, string dist, string postal, bool eInv, int daysAgo) =>
            new()
            {
                Type = CustomerType.Corporate, Name = name, CompanyName = company, TaxNumber = tax, TaxOffice = office,
                Phone = phone, Email = email, Address = addr, City = city, District = dist, PostalCode = postal,
                IsActive = true, IsEInvoicePayer = eInv, EInvoiceAlias = eInv ? $"urn:mail:{tax}pk" : null,
                CreatedAt = Epoch.AddDays(daysAgo)
            };

        Customer Ind(string name, string phone, string email, string addr, string city, string dist, string postal, int daysAgo) =>
            new()
            {
                Type = CustomerType.Individual, Name = name, Phone = phone, Email = email, Address = addr,
                City = city, District = dist, PostalCode = postal, IsActive = true, CreatedAt = Epoch.AddDays(daysAgo)
            };
    }

    private async Task SeedYearOfOperationsAsync(
        List<Product> products, List<Warehouse> warehouses, List<Customer> customers,
        List<User> staff, User admin, Random rng)
    {
        var salesUsers = staff.Where(u => u.Role is UserRole.Sales or UserRole.SeniorSales or UserRole.Admin).ToList();
        var whUsers = staff.Where(u => u.Role is UserRole.Warehouse or UserRole.SeniorWarehouse or UserRole.Admin).ToList();
        var movements = new List<StockMovement>();
        var movementCount = 0;
        if (_context.Database.IsRelational())
            _context.Database.SetCommandTimeout(180);
        var today = DateTime.UtcNow.Date;

        foreach (var p in products)
        {
            var w = warehouses[rng.Next(warehouses.Count)];
            var u = Pick(whUsers, rng);
            var when = p.CreatedAt.AddHours(4);
            movements.Add(Move(p.Id, w.Id, null, MovementType.In, 80 + rng.Next(40, 220), when, u, $"Açılış mal kabul — {p.Name}"));
        }

        for (var month = 1; month <= 24; month++)
        {
            for (var n = 0; n < 4; n++)
            {
                var p = products[rng.Next(products.Count)];
                var w = warehouses[rng.Next(warehouses.Count)];
                var u = Pick(whUsers, rng);
                var when = Epoch.AddDays(month * 30 + n * 3).AddHours(rng.Next(8, 17));
                if (when > today) continue;
                movements.Add(Move(p.Id, w.Id, null, MovementType.In, 12 + rng.Next(8, 60), when, u, $"Tedarikçi teslimatı — {p.Name}"));
            }
        }

        for (var m = 1; m <= 24; m++)
        {
            var p = products[rng.Next(products.Count)];
            var src = warehouses[rng.Next(warehouses.Count)];
            var dst = warehouses[(warehouses.IndexOf(src) + 1 + rng.Next(warehouses.Count - 1)) % warehouses.Count];
            var u = Pick(whUsers, rng);
            var when = Epoch.AddDays(m * 28 + rng.Next(3)).AddHours(10);
            if (when > today) continue;
            movements.Add(Move(p.Id, src.Id, dst.Id, MovementType.Transfer, 4 + rng.Next(2, 16), when, u,
                $"{src.Code} → {dst.Code} transfer — {p.Name}"));
        }

        for (var q = 1; q <= 8; q++)
        {
            var p = products[rng.Next(products.Count)];
            var w = warehouses[0];
            var u = Pick(whUsers, rng);
            var when = Epoch.AddDays(q * 90);
            if (when > today) continue;
            var adjustmentQuantity = rng.Next(2, 12);
            var adjustmentDelta = q % 2 == 0 ? adjustmentQuantity : -adjustmentQuantity;
            movements.Add(Move(p.Id, w.Id, null, MovementType.Adjustment, adjustmentQuantity, when, u,
                "Dönem sonu sayım düzeltmesi", adjustmentDelta));
            movements.Add(Move(p.Id, w.Id, null, MovementType.Return, rng.Next(1, 6), when.AddDays(4), u, "Müşteri iadesi"));
        }

        var orderSeq = new Dictionary<int, int>();
        var invoiceSeq = new Dictionary<int, int>();
        var spanDays = Math.Max(60, (int)(today - Epoch).TotalDays - 1);
        const int orderCount = 480;
        for (var i = 0; i < orderCount; i++)
        {
            var dayOffset = (int)((i / (double)(orderCount - 1)) * spanDays);
            var orderDate = Epoch.AddDays(dayOffset).AddHours(rng.Next(8, 18)).AddMinutes(rng.Next(0, 50));
            if (orderDate > today.AddDays(-1))
                orderDate = today.AddDays(-1).AddHours(rng.Next(9, 16));

            var customer = customers[rng.Next(customers.Count)];
            var wh = warehouses[rng.Next(warehouses.Count)];
            var creator = Pick(salesUsers, rng);
            var bucket = i % 10;
            var status = bucket switch
            {
                0 => OrderStatus.Draft,
                1 => OrderStatus.Confirmed,
                2 => OrderStatus.Cancelled,
                _ => OrderStatus.Invoiced
            };
            var fulfill = status is OrderStatus.Invoiced or OrderStatus.Confirmed
                ? (FulfillmentStatus)rng.Next(0, 5)
                : FulfillmentStatus.None;

            orderSeq.TryGetValue(orderDate.Year, out var yearOrder);
            yearOrder++;
            orderSeq[orderDate.Year] = yearOrder;
            var order = new SalesOrder
            {
                OrderNumber = $"SIP-{orderDate.Year}-{yearOrder:D5}",
                CustomerId = customer.Id,
                WarehouseId = wh.Id,
                Status = status,
                FulfillmentStatus = fulfill,
                CreatedByUserId = creator.Id,
                CreatedAt = orderDate,
                Notes = status == OrderStatus.Cancelled ? "Müşteri vazgeçti" : $"{customer.DisplayName} siparişi",
                DeliveryAddress = string.Join(", ", new[] { customer.Address, customer.District, customer.City }.Where(s => !string.IsNullOrWhiteSpace(s)))
            };

            var itemCount = rng.Next(1, 5);
            var used = new HashSet<int>();
            for (var k = 0; k < itemCount; k++)
            {
                int idx;
                do { idx = rng.Next(products.Count); } while (!used.Add(idx) && used.Count < products.Count);
                var p = products[idx];
                var item = new SalesOrderItem
                {
                    ProductId = p.Id,
                    ProductName = p.Name,
                    ProductCode = p.Code,
                    Quantity = rng.Next(1, 18),
                    UnitPrice = p.UnitPrice.Amount,
                    VatRate = 20m,
                    DiscountRate = rng.Next(0, 5) == 0 ? 10m : (rng.Next(0, 4) == 0 ? 5m : 0m)
                };
                item.Calculate();
                order.Items.Add(item);
            }
            order.RecalculateTotals();
            _context.SalesOrders.Add(order);
            await _context.SaveChangesAsync();

            if (status == OrderStatus.Invoiced)
            {
                var invDate = orderDate.AddHours(rng.Next(1, 8));
                invoiceSeq.TryGetValue(invDate.Year, out var yearInvoice);
                yearInvoice++;
                invoiceSeq[invDate.Year] = yearInvoice;
                var invoice = new Invoice
                {
                    InvoiceNumber = $"GLS{invDate.Year}{yearInvoice:D6}",
                    Type = InvoiceType.Sales,
                    CustomerId = customer.Id,
                    SalesOrderId = order.Id,
                    WarehouseId = wh.Id,
                    Status = InvoiceStatus.Issued,
                    IssueDate = invDate,
                    DueDate = invDate.AddDays(customer.Type == CustomerType.Corporate ? 30 : 7),
                    CreatedByUserId = creator.Id,
                    CreatedAt = invDate,
                    Notes = $"Sipariş {order.OrderNumber}"
                };
                foreach (var oi in order.Items)
                {
                    var ii = new InvoiceItem
                    {
                        ProductId = oi.ProductId,
                        ProductName = oi.ProductName,
                        ProductCode = oi.ProductCode,
                        Quantity = oi.Quantity,
                        UnitPrice = oi.UnitPrice,
                        VatRate = oi.VatRate,
                        DiscountRate = oi.DiscountRate
                    };
                    ii.Calculate();
                    invoice.Items.Add(ii);
                }
                invoice.RecalculateTotals();
                _context.Invoices.Add(invoice);

                foreach (var oi in order.Items)
                {
                    movements.Add(Move(oi.ProductId, wh.Id, null, MovementType.Sale, oi.Quantity, invDate, creator,
                        $"Satış — {invoice.InvoiceNumber}"));
                }
            }
            else if (status is OrderStatus.Confirmed)
            {
                foreach (var oi in order.Items)
                    movements.Add(Move(oi.ProductId, wh.Id, null, MovementType.Out, oi.Quantity, orderDate, creator,
                        $"Sevkiyat — {order.OrderNumber}"));
            }

            if (i % 40 == 39)
                await FlushMovementsAsync();
        }

        await FlushMovementsAsync();
        _logger.LogInformation("{Orders} sipariş ve {Mov} stok hareketi oluşturuldu.", orderCount, movementCount);

        async Task FlushMovementsAsync()
        {
            if (movements.Count == 0)
                return;
            movementCount += movements.Count;
            _context.StockMovements.AddRange(movements);
            await _context.SaveChangesAsync();
            movements.Clear();
        }
    }

    private static StockMovement Move(
        int productId,
        int warehouseId,
        int? dest,
        MovementType type,
        decimal qty,
        DateTime when,
        User user,
        string notes,
        decimal? quantityDelta = null) =>
        new()
        {
            ProductId = productId,
            WarehouseId = warehouseId,
            DestinationWarehouseId = dest,
            MovementType = type,
            Quantity = qty,
            QuantityDelta = quantityDelta,
            Date = when,
            UserId = user.Id,
            CreatedByUsername = user.Username,
            Notes = notes,
            CreatedAt = when,
            IpAddress = "10.20.30." + (10 + user.Id % 40)
        };

    private static User Pick(List<User> users, Random rng) => users[rng.Next(users.Count)];

    private async Task SeedAuditLogsAsync(List<Product> products, List<Customer> customers, List<User> staff, User admin)
    {
        var logs = new List<AuditLog>();
        foreach (var u in staff)
        {
            for (var i = 0; i < 8; i++)
            {
                logs.Add(new AuditLog
                {
                    ActionType = i == 3 ? AuditActionType.FailedLogin : AuditActionType.Login,
                    EntityType = "User",
                    EntityId = u.Id,
                    EntityDescription = u.Username,
                    Username = u.Username,
                    UserId = u.Id,
                    IpAddress = $"192.168.10.{10 + u.Id}",
                    Timestamp = Epoch.AddDays(i * 40 + u.Id)
                });
            }
        }

        for (var i = 0; i < Math.Min(12, products.Count); i++)
            logs.Add(new AuditLog { ActionType = AuditActionType.Create, EntityType = "Product", EntityId = products[i].Id, EntityDescription = products[i].Name, Username = admin.Username, UserId = admin.Id, IpAddress = "192.168.10.10", Timestamp = products[i].CreatedAt });

        for (var i = 0; i < Math.Min(10, customers.Count); i++)
            logs.Add(new AuditLog { ActionType = AuditActionType.Create, EntityType = "Customer", EntityId = customers[i].Id, EntityDescription = customers[i].DisplayName, Username = "selin.satis", Timestamp = customers[i].CreatedAt });

        logs.Add(new AuditLog { ActionType = AuditActionType.Update, EntityType = "Product", EntityId = products[0].Id, EntityDescription = products[0].Name + " fiyat", Username = admin.Username, UserId = admin.Id, IpAddress = "192.168.10.10", Details = "{\"field\":\"UnitPrice\"}", Timestamp = DateTime.UtcNow.AddDays(-40) });
        logs.Add(new AuditLog { ActionType = AuditActionType.Update, EntityType = "Warehouse", EntityId = 1, EntityDescription = "Ana Depo adres", Username = "elif.depo", IpAddress = "10.20.30.14", Timestamp = DateTime.UtcNow.AddDays(-20) });

        _context.AuditLogs.AddRange(logs);
        await _context.SaveChangesAsync();
    }

    private async Task SeedNotificationsAsync(List<Product> products, User admin)
    {
        var now = DateTime.UtcNow;
        var list = new List<Notification>
        {
            Notification.CreateLowStockAlert(products[0].Id, products[0].Name, 4, products[0].MinStockLevel),
            Notification.CreateLowStockAlert(products[3].Id, products[3].Name, 3, products[3].MinStockLevel),
            Notification.CreateStockRestoredNotification(products[6].Id, products[6].Name, 400),
            Notification.CreateLargeMovementNotification(1, products[4].Name, 90, "Toptan Satış"),
            Notification.CreateNewSalesOrderNotification("SIP-2025-00012", "Şahin Market Zinciri A.Ş.", "mehmet.satis"),
            Notification.CreateNewSalesOrderNotification("SIP-2025-00048", "Yılmaz Elektronik A.Ş.", "selin.satis"),
            Notification.CreateSystemNotification("Yıl sonu sayımı", "2025 dönem sonu sayımı tamamlandı."),
            Notification.CreateLargeMovementNotification(2, products[1].Name, 40, "Sevkiyat"),
        };
        for (var i = 0; i < list.Count; i++)
        {
            list[i].UserId = admin.Id;
            list[i].CreatedAt = now.AddDays(-120 + i * 12);
            if (i < 3) { list[i].IsRead = true; list[i].ReadAt = list[i].CreatedAt.AddHours(3); }
        }
        _context.Notifications.AddRange(list);
        await _context.SaveChangesAsync();
    }
}
