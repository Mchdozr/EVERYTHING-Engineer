using EstokDemo.API.Configuration;
using EstokDemo.API.Extensions;
using EstokDemo.API.Options;
using EstokDemo.API.Services;
using EstokDemo.Application.Interfaces;
using EstokDemo.Application.Mappings;
using EstokDemo.Application.Services;
using EstokDemo.Core.Domain.Events;
using EstokDemo.Core.Domain.Services;
using EstokDemo.Core.Interfaces;
using EstokDemo.Application.Validators;
using EstokDemo.Infrastructure.Data;
using EstokDemo.Infrastructure.EInvoice;
using EstokDemo.Infrastructure.EInvoice.Gateways;
using EstokDemo.Infrastructure.EInvoice.Security;
using EstokDemo.Infrastructure.EInvoice.Workers;
using EstokDemo.Infrastructure.Events;
using EstokDemo.Infrastructure.Repositories;
using FluentValidation;
using FluentValidation.AspNetCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using System.Threading.RateLimiting;

// VS: launchSettings .env okumaz — ust klasorlerdeki .env (GLASTOKDEMO/.env)
LocalEnvLoader.LoadFromAncestorDirectories(AppContext.BaseDirectory);

var builder = WebApplication.CreateBuilder(args);

// Add services to the container
builder.Services.AddControllers(options =>
{
    // Tüm controller action'lardaki "id" route parametresini >= 1 zorunlu kılar.
    options.Filters.Add<EstokDemo.API.Common.PositiveIdValidationFilter>();
});

// Add FluentValidation (modern API)
builder.Services.AddValidatorsFromAssemblyContaining<CreateProductDtoValidator>();
builder.Services.AddFluentValidationAutoValidation();
builder.Services.AddFluentValidationClientsideAdapters();
// Swagger sadece Development ortaminda gerekli — production'da reflection + schema
// tarama maliyeti odenmesin diye registration'i da gate altina aliyoruz.
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen();
}

// Add AutoMapper - tek assembly'den tüm profile'ları yükler
// ÜRN-03: AutoMapper 15+ RPL-1.5 veya ticari lisanslı; kapalı kaynak dağıtımda lisans anahtarı gerekir
// (küçük firmalar için ücretsiz Community anahtarı: automapper.io). Env: AutoMapper__LicenseKey.
builder.Services.AddAutoMapper(
    cfg => cfg.LicenseKey = builder.Configuration["AutoMapper:LicenseKey"],
    typeof(ProductMappingProfile).Assembly);

// ÜRN-03: QuestPDF lisans türü (Community / Professional / Enterprise). Env: QuestPdf__License.
// Community yalnızca yıllık cirosu eşiğin altındaki kuruluşlar içindir; ticari satışta lisans koşullarını teyit edin.
if (Enum.TryParse<QuestPDF.Infrastructure.LicenseType>(builder.Configuration["QuestPdf:License"], ignoreCase: true, out var questPdfLicense))
    QuestPDF.Settings.License = questPdfLicense;

// Add Application Services
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<IProductFileImportService, ProductFileImportService>();
builder.Services.AddScoped<EstokDemo.Application.Services.IWarehouseService, EstokDemo.Application.Services.WarehouseService>();
builder.Services.AddScoped<EstokDemo.Application.Services.ICategoryService, EstokDemo.Application.Services.CategoryService>();
builder.Services.AddScoped<ISearchService, EstokDemo.Infrastructure.Services.SearchService>();
builder.Services.AddScoped<INotificationService, EstokDemo.Infrastructure.Services.NotificationService>();
builder.Services.AddScoped<EstokDemo.Application.Services.ICustomerService, EstokDemo.Application.Services.CustomerService>();
builder.Services.AddScoped<EstokDemo.Application.Services.ISalesOrderService, EstokDemo.Application.Services.SalesOrderService>();
builder.Services.AddScoped<EstokDemo.Application.Services.IInvoiceService, EstokDemo.Application.Services.InvoiceService>();
builder.Services.AddScoped<EstokDemo.Application.Services.IInvoicePdfService, EstokDemo.Infrastructure.Services.InvoicePdfService>();
builder.Services.AddScoped<IDashboardService, EstokDemo.Infrastructure.Services.DashboardService>();

// Telegram Notification Service
builder.Services.AddHttpClient<ITelegramService, EstokDemo.Infrastructure.Services.TelegramService>();
builder.Services.AddScoped<ITelegramOutboxRepository, EstokDemo.Infrastructure.Repositories.TelegramOutboxRepository>();
builder.Services.AddHostedService<EstokDemo.Infrastructure.Services.TelegramBotHostedService>();
builder.Services.AddHostedService<EstokDemo.Infrastructure.Services.TelegramOutboxWorker>();
// GÜV-17 (KVKK saklama/imha): süresi dolan token, bildirim, Telegram kuyruğu, denetim kaydı vb.
// "DataRetention" bölümüyle süreler değiştirilebilir (gün; 0 = süresiz).
builder.Services.AddSingleton(EstokDemo.Infrastructure.Services.DataRetentionOptions.From(builder.Configuration));
builder.Services.AddScoped<EstokDemo.Infrastructure.Services.DataRetentionService>();
builder.Services.AddScoped<EstokDemo.Infrastructure.Services.CustomerPrivacyService>();
builder.Services.AddScoped<EstokDemo.Infrastructure.Services.SetupStatusService>();
builder.Services.AddHostedService<EstokDemo.Infrastructure.Services.DataRetentionWorker>();
builder.Services.AddHttpClient("EInvoice.Uyumsoft");

// e-Fatura Services
builder.Services.AddScoped<IEInvoiceOrchestrator, EInvoiceOrchestrator>();
builder.Services.AddScoped<IUblTrXmlBuilder, UblTrXmlBuilder>();
builder.Services.AddSingleton<IEInvoiceGatewayFactory, EInvoiceGatewayFactory>();
builder.Services.AddSingleton<IEInvoiceXmlStorage, EInvoiceXmlStorage>();
builder.Services.AddSingleton<ICredentialProtector, CredentialProtector>();
builder.Services.AddHostedService<EInvoiceOutboxWorker>();
builder.Services.AddHostedService<EInvoiceStatusPoller>();

// Add DbContext - LIFETIME CONSTRAINT (do not change without reading first):
// AddDbContext is Scoped (per-HTTP-request). UnitOfWork holds _transaction + _pendingEvents
// as instance state and assumes a fresh DbContext per request. AddDbContextPool would
// reset the DbContext but NOT the UnitOfWork — pooling will silently leak transaction
// state across requests. If pooling is needed for perf, also wire UnitOfWork to reset
// _transaction = null and _pendingEvents.Clear() on lease (e.g. via IResettableService).
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

// GÜV-09: sipariş, fatura, stok hareketi, müşteri, firma profili ve ürün katalog değişiklikleri
// merkezi olarak denetim kaydına yazılır (EF SaveChanges interceptor).
builder.Services.AddSingleton<EstokDemo.Infrastructure.Auditing.IAuditActor, EstokDemo.API.Services.HttpAuditActor>();
builder.Services.AddSingleton<EstokDemo.Infrastructure.Auditing.AuditSaveChangesInterceptor>();

builder.Services.AddDbContext<ApplicationDbContext>((serviceProvider, options) =>
{
    options.UseSqlServer(connectionString);
    options.AddInterceptors(serviceProvider.GetRequiredService<EstokDemo.Infrastructure.Auditing.AuditSaveChangesInterceptor>());
    EfCoreWarningPolicy.Configure(options, builder.Environment.EnvironmentName);
});

builder.Services.AddHealthChecks()
    .AddDbContextCheck<ApplicationDbContext>("database");

// Add Repositories
builder.Services.AddScoped<IProductRepository, ProductRepository>();
builder.Services.AddScoped<IUnitOfMeasureRepository, UnitOfMeasureRepository>();
builder.Services.AddScoped<IBusinessSettingsRepository, BusinessSettingsRepository>();
builder.Services.AddScoped<IBusinessSettingsService, BusinessSettingsService>();
builder.Services.AddScoped<IUnitOfMeasureService, UnitOfMeasureService>();
builder.Services.AddScoped<ILoginAttemptRepository, LoginAttemptRepository>();
builder.Services.AddScoped<IIdempotencyRepository, IdempotencyRepository>();
builder.Services.AddScoped<ICategoryRepository, CategoryRepository>();
builder.Services.AddScoped<IWarehouseRepository, WarehouseRepository>();
builder.Services.AddScoped<IStockMovementRepository, StockMovementRepository>();
builder.Services.AddScoped<IStockLevelRepository, StockLevelRepository>();
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IAuditLogRepository, AuditLogRepository>();
builder.Services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
builder.Services.AddScoped<INotificationRepository, EstokDemo.Infrastructure.Repositories.NotificationRepository>();
builder.Services.AddScoped<ICustomerRepository, EstokDemo.Infrastructure.Repositories.CustomerRepository>();
builder.Services.AddScoped<ISalesOrderRepository, EstokDemo.Infrastructure.Repositories.SalesOrderRepository>();
builder.Services.AddScoped<IInvoiceRepository, EstokDemo.Infrastructure.Repositories.InvoiceRepository>();
builder.Services.AddScoped<ICompanyProfileRepository, CompanyProfileRepository>();
builder.Services.AddScoped<IEInvoiceOutboxRepository, EInvoiceOutboxRepository>();
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();

// Report-specific repository interfaces (return DTOs for report generation)
builder.Services.AddScoped<IStockLevelReportRepository, StockLevelRepository>();
builder.Services.AddScoped<IStockMovementReportRepository, StockMovementRepository>();

// Add Domain Services
builder.Services.AddScoped<IInventoryService, InventoryService>();

// Add Audit Logging Service
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IAuditLogService, AuditLogService>();

// Add Domain Events Infrastructure
builder.Services.AddScoped<IDomainEventDispatcher, DomainEventDispatcher>();

// Add Domain Event Handlers
builder.Services.AddScoped<EstokDemo.Core.Domain.Events.IDomainEventHandler<StockLevelChangedEvent>, StockLevelChangedEventHandler>();
builder.Services.AddScoped<EstokDemo.Core.Domain.Events.IDomainEventHandler<StockCountShortageEvent>, StockCountShortageEventHandler>();
builder.Services.AddScoped<EstokDemo.Core.Domain.Events.IDomainEventHandler<ProductPriceChangedEvent>, ProductPriceChangedEventHandler>();

// Add JWT Authentication
var jwtSettings = builder.Configuration.GetSection("JwtSettings");

// Production'da JWT secret SADECE env var'dan okunmali — appsettings.json fallback'i,
// repo'ya commit edilmis bir secret'i yanlislikla canli ortamda imza anahtari yapardi.
string? secretKey;
if (builder.Environment.IsDevelopment())
{
    secretKey = Environment.GetEnvironmentVariable("JWT_SECRET_KEY")
        ?? builder.Configuration["JwtSettings:SecretKey"];
}
else
{
    secretKey = Environment.GetEnvironmentVariable("JWT_SECRET_KEY");
    if (!string.IsNullOrEmpty(builder.Configuration["JwtSettings:SecretKey"]))
    {
        throw new InvalidOperationException(
            "Production'da JwtSettings:SecretKey appsettings dosyasinda olmamali. Sadece JWT_SECRET_KEY env var kullan.");
    }
}

if (string.IsNullOrEmpty(secretKey))
    throw new InvalidOperationException("JWT SecretKey yapılandırılmadı. JWT_SECRET_KEY env var'ı ayarlayın.");

if (System.Text.Encoding.UTF8.GetByteCount(secretKey) < 32)
    throw new InvalidOperationException("JWT SecretKey en az 32 byte (256-bit) olmalıdır.");

var issuer = jwtSettings["Issuer"] ?? throw new InvalidOperationException("JWT Issuer not configured");
var audience = jwtSettings["Audience"] ?? throw new InvalidOperationException("JWT Audience not configured");

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = issuer,
        ValidAudience = audience,
        IssuerSigningKey = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(
            System.Text.Encoding.UTF8.GetBytes(secretKey)),
        // Default 5dk tolerans gereksiz: 60dk token'da %8'lik geçerlilik uzaması demek.
        ClockSkew = TimeSpan.Zero
    };
    // GÜV-02 / GÜV-03: pasif kullanıcı ve değişen rol/izin/şifre (güvenlik damgası) anında reddedilir.
    options.Events = new Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerEvents
    {
        OnTokenValidated = async context =>
        {
            var validator = context.HttpContext.RequestServices
                .GetRequiredService<EstokDemo.API.Security.UserSessionValidator>();
            if (context.Principal == null
                || !await validator.IsValidAsync(context.Principal, context.HttpContext.RequestAborted))
            {
                context.Fail("Oturum sonlandırıldı.");
            }
        }
    };
});
builder.Services.AddScoped<EstokDemo.API.Security.UserSessionValidator>();

builder.Services.AddAuthorization();

// Add Rate Limiting (Development: gevşek limitler — Blazor Server giriş sonrası paralel istek patlaması 429 üretmesin)
var isDevelopment = builder.Environment.IsDevelopment();
var environmentName = builder.Environment.EnvironmentName;
// GÜV-01: X-Client-IP'ye yalnızca Blazor (compose servisi "blazor") / yapılandırılan proxy'lerden güven.
builder.Services.Configure<ClientIpOptions>(builder.Configuration.GetSection(ClientIpOptions.SectionName));
builder.Services.AddSingleton<EstokDemo.API.Helpers.TrustedProxyRegistry>();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy("LoginRateLimit", httpContext =>
        RateLimitPartition.GetSlidingWindowLimiter(
            partitionKey: EstokDemo.API.Helpers.ClientIpResolver.ResolveForLogin(httpContext),
            factory: _ => new SlidingWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = isDevelopment ? 30 : 20,
                Window = TimeSpan.FromMinutes(5),
                SegmentsPerWindow = 5
            }));

    options.AddPolicy("ScraperRateLimit", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: EstokDemo.API.Helpers.ClientIpResolver.ResolveRateLimitPartition(httpContext),
            factory: _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1)
            }));

    options.AddPolicy("ReportRateLimit", httpContext =>
    {
        if (RateLimitEnvironmentPolicy.ShouldBypassCapacityLimiter(environmentName))
            return RateLimitPartition.GetNoLimiter("performance-reports");

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: EstokDemo.API.Helpers.ClientIpResolver.ResolveRateLimitPartition(httpContext),
            factory: _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = RateLimitEnvironmentPolicy.GetReportPermitLimit(environmentName),
                Window = TimeSpan.FromMinutes(1)
            });
    });

    // Search: indekssiz LIKE'larda her istek pahali olabilir.
    options.AddPolicy("SearchRateLimit", httpContext =>
    {
        if (RateLimitEnvironmentPolicy.ShouldBypassCapacityLimiter(environmentName))
            return RateLimitPartition.GetNoLimiter("performance-search");

        return RateLimitPartition.GetSlidingWindowLimiter(
            partitionKey: EstokDemo.API.Helpers.ClientIpResolver.ResolveRateLimitPartition(httpContext),
            factory: _ => new SlidingWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = RateLimitEnvironmentPolicy.GetSearchPermitLimit(environmentName),
                Window = TimeSpan.FromMinutes(1),
                SegmentsPerWindow = 6
            });
    });

    // PDF generation: in-process render → CPU/memory yogun.
    options.AddPolicy("PdfRateLimit", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: EstokDemo.API.Helpers.ClientIpResolver.ResolveRateLimitPartition(httpContext),
            factory: _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1)
            }));

    // BCrypt verify CPU yogun — change password kotuye kullanılmasin.
    options.AddPolicy("PasswordChangeRateLimit", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: EstokDemo.API.Helpers.ClientIpResolver.ResolveRateLimitPartition(httpContext),
            factory: _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(5)
            }));

    // Logout: cheap ama hala IO + DB write — stolen token icin spamlanmasin.
    options.AddPolicy("LogoutRateLimit", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: EstokDemo.API.Helpers.ClientIpResolver.ResolveRateLimitPartition(httpContext),
            factory: _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1)
            }));

    // Admin (UsersController, audit log dump vb.) — bulk exfil / log scraping cap'i.
    options.AddPolicy("AdminApiRateLimit", httpContext =>
        RateLimitPartition.GetSlidingWindowLimiter(
            partitionKey: EstokDemo.API.Helpers.ClientIpResolver.ResolveRateLimitPartition(httpContext),
            factory: _ => new SlidingWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = 60,
                Window = TimeSpan.FromMinutes(1),
                SegmentsPerWindow = 6
            }));

    // GLOBAL: tüm endpoint'lere user (veya IP) bazli baseline cap.
    // Kontrolsüz volumetric abuse'a karsi son savunma; per-policy limitler yine onde calisir.
    if (RateLimitEnvironmentPolicy.ShouldBypassGlobalLimiter(environmentName))
    {
        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(_ =>
            RateLimitPartition.GetNoLimiter("development-or-performance"));
    }
    else
    {
        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
            RateLimitPartition.GetTokenBucketLimiter(
                partitionKey: EstokDemo.API.Helpers.ClientIpResolver.ResolveRateLimitPartition(httpContext),
                factory: _ => new TokenBucketRateLimiterOptions
                {
                    TokenLimit = RateLimitEnvironmentPolicy.GetGlobalPermitLimit(environmentName),
                    ReplenishmentPeriod = TimeSpan.FromMinutes(1),
                    TokensPerPeriod = RateLimitEnvironmentPolicy.GetGlobalPermitLimit(environmentName),
                    AutoReplenishment = true,
                    QueueLimit = 0
                }));
    }
});

// HSTS: production'da Caddy zaten ekliyor ama Caddy bypass edilen senaryolarda
// (debug, internal NodePort, alternate ingress) tarayici tarafinda HTTPS pinning
// olmasi icin uygulamadan da emit ediyoruz. Sure Caddy policy ile uyumlu.
builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(365);
    options.IncludeSubDomains = true;
    options.Preload = true;
});

// Kestrel limit'leri: default 30MB body limit JSON-only API icin asiri buyuk.
// Bunu 1MB'a cek — POST /api/* dahil hicbir endpoint bundan fazlasini beklemiyor.
// Daha buyuk gerektigi yerde [RequestSizeLimit] attribute'u ile per-action override yapilabilir.
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 1_048_576;            // 1 MB
    options.Limits.MaxRequestHeadersTotalSize = 32 * 1024;     // 32 KB
    options.Limits.MaxRequestLineSize = 8 * 1024;              // 8 KB
});

// Configure CORS Options
builder.Services.Configure<EstokDemo.API.Options.CorsOptions>(
    builder.Configuration.GetSection(EstokDemo.API.Options.CorsOptions.SectionName));

// Add CORS
var corsOptions = builder.Configuration.GetSection(EstokDemo.API.Options.CorsOptions.SectionName).Get<EstokDemo.API.Options.CorsOptions>();

// GUVENLIK: AllowedOrigins boş/null ise startup'ta patlat. Onceden burada bir
// localhost dev fallback'i vardi; "Cors__AllowedOrigins__*" env var'larinin atanmadigi
// bir prod deploy'unda sessizce localhost origin'lerini whitelist'e koyuyordu —
// bir attacker'in DNS/hosts yanitiyla "localhost" -> attacker box yapmasi durumunda
// authenticated cross-origin erisim acmaktaydi. Fail-closed davran.
if (corsOptions?.AllowedOrigins == null || corsOptions.AllowedOrigins.Length == 0)
{
    throw new InvalidOperationException(
        "CORS: AllowedOrigins zorunludur. Cors:AllowedOrigins config (ya da " +
        "Cors__AllowedOrigins__0 env var) ile en az bir origin tanimlayin.");
}

// AllowCredentials + AllowAnyOrigin kombinasyonu CORS spec'ine gore gecersiz; ayrica
// boş AllowedOrigins ile credential ack zaten tehlikeli. Yukarida AllowedOrigins=0
// fail-closed oldugu icin bu kontrol artik defansiyel — geride birakildi.
if (corsOptions.AllowCredentials
    && (corsOptions.AllowedOrigins == null || corsOptions.AllowedOrigins.Length == 0))
{
    throw new InvalidOperationException(
        "CORS: AllowCredentials=true iken AllowedOrigins zorunludur. " +
        "Ya ozel origin listesi tanimlayin ya da AllowCredentials'i false yapin.");
}

// Production'da appsettings.json localhost origin'leri ile Docker Cors__AllowedOrigins__*
// birlesince tam override olmayabiliyor; dev origin'leri whitelist'ten dusur (guvenlik).
if (!builder.Environment.IsDevelopment())
{
    var localOriginPattern = new System.Text.RegularExpressions.Regex(
        @"^https?://(localhost(:|/|$)|127\.|0\.0\.0\.0)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    var leakedDevOrigins = corsOptions.AllowedOrigins
        .Where(o => !string.IsNullOrWhiteSpace(o) && localOriginPattern.IsMatch(o))
        .ToArray();

    if (leakedDevOrigins.Length > 0)
    {
        corsOptions.AllowedOrigins = corsOptions.AllowedOrigins
            .Where(o => string.IsNullOrWhiteSpace(o) || !localOriginPattern.IsMatch(o))
            .ToArray();
        Console.WriteLine(
            "[EstokDemo] CORS: Production'da " + leakedDevOrigins.Length +
            " dev origin filtrelendi: " + string.Join(", ", leakedDevOrigins));
    }

    if (corsOptions.AllowedOrigins.Length == 0)
    {
        throw new InvalidOperationException(
            "CORS: Production'da gecerli origin kalmadi. docker-compose'da Cors__AllowedOrigins__0..N " +
            "(https://alanadiniz.com) tanimlayin veya appsettings.Production.json kullanin.");
    }
}

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowBlazor", policy =>
    {
        // Yukaridaki guard AllowedOrigins != empty oldugunu garantiledigi icin
        // burada fallback yok — fail-closed: hatali config = startup hatasi.
        policy.WithOrigins(corsOptions.AllowedOrigins);

        if (corsOptions.AllowAnyHeader)
            policy.AllowAnyHeader();
        if (corsOptions.AllowAnyMethod)
            policy.AllowAnyMethod();
        if (corsOptions.AllowCredentials)
            policy.AllowCredentials();
    });
});

// Add Data Protection (e-Fatura credential encryption)
builder.Services.AddDataProtection();

// Add Memory Cache
builder.Services.AddMemoryCache();

// Add HttpContextAccessor for services
builder.Services.AddHttpContextAccessor();

// Configure Cache Options
builder.Services.Configure<EstokDemo.API.Options.CacheOptions>(
    builder.Configuration.GetSection(EstokDemo.API.Options.CacheOptions.SectionName));

// Cache config invariantini startup'ta dogrula — sliding>=absolute production'da anlik
// evict yaratir, sessiz cache miss kasirgasi olusturur.
{
    var cacheOpts = builder.Configuration
        .GetSection(EstokDemo.API.Options.CacheOptions.SectionName)
        .Get<EstokDemo.API.Options.CacheOptions>() ?? new EstokDemo.API.Options.CacheOptions();
    cacheOpts.Validate();
}

// Add HttpClient for Scraper Service
builder.Services.AddHttpClient<LedarabulScraperService>();

// Add URL Validation Service (SSRF Protection)
builder.Services.AddSingleton<IUrlValidationService, UrlValidationService>();

// Add Admin Initialization Service
builder.Services.AddScoped<IAdminInitializationService, AdminInitializationService>();

// Add Demo Data Seeder
builder.Services.AddScoped<IDemoDataSeeder, DemoDataSeeder>();
builder.Services.AddScoped<IPerformanceDataStore, SqlServerPerformanceDataStore>();
builder.Services.AddScoped<IPerformanceDataSeeder, PerformanceDataSeeder>();

// Add Scraper Service
builder.Services.AddScoped<LedarabulScraperService>();

// Validate required configuration sections
var requiredSections = new[] { "ConnectionStrings", "JwtSettings" };
foreach (var section in requiredSections)
{
    if (!builder.Configuration.GetSection(section).Exists())
    {
        throw new InvalidOperationException($"Required configuration section '{section}' is missing");
    }
}

EstokDemo.API.Telemetry.ObservabilityExtensions.AddObservability(builder);

var app = builder.Build();

// Configure the HTTP request pipeline
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
else
{
    // HSTS yalnizca Production'da. Caddy bypass edilen senaryolarda da
    // (debug, internal LAN, alternate ingress) tarayici HTTPS'i pin'lesin.
    app.UseHsts();
}

app.UseHttpsRedirection();

// Defense-in-depth: API kendi guvenlik header'larini eksiksiz emit etsin
// (Caddy duserse veya istek dogrudan Kestrel'e gelirse bile). UseRouting'den
// once cagriliyor ki tum yanitlar (404 dahil) bu header'lari tasimasin.
app.UseApiSecurityHeaders();

// Global Exception Handler
app.UseMiddleware<EstokDemo.API.Middleware.GlobalExceptionHandlerMiddleware>();

// Endpoint routing — endpoint-aware policies (ileride eklenecek route-bazli rate limit
// veya CORS policy attribute'lari) icin acikca cagriyoruz.
app.UseRouting();

app.UseCors("AllowBlazor");
EstokDemo.API.Telemetry.ObservabilityExtensions.UseHttpErrorMetrics(app);
app.UseAuthentication();
// GÜV-14: limiter kimlik doğrulamadan SONRA — bölümler kullanıcıya göre (ClientIpResolver.ResolveRateLimitPartition).
// Önce çalıştığında User boştu; tüm arayüz kullanıcıları Blazor konteynerinin IP'sinde tek kotayı paylaşıyordu.
app.UseRateLimiter();
app.UseAuthorization();
EstokDemo.API.Telemetry.ObservabilityExtensions.MapMetricsEndpoint(app);
app.MapHealthChecks("/health");
app.MapControllers();

// GÜV-12 / OPS-05: MIGRATE_ONLY=true → migration + şema güncellemesi + admin hazırlığı yapılır ve süreç çıkar
// (web sunucusu açılmaz). Deploy'da şema değişikliği yetkili bağlantıyla tek seferlik çalıştırılır
// (scripts/migrate.sh); sürekli çalışan API yalnızca okuma/yazma yetkili kullanıcıyla bağlanabilir.
var migrateOnly = string.Equals(Environment.GetEnvironmentVariable("MIGRATE_ONLY"), "true", StringComparison.OrdinalIgnoreCase);

// Apply pending migrations (auto-migrate only in Development; Production requires ENABLE_AUTO_MIGRATION=true)
if (migrateOnly || app.Environment.IsDevelopment() || Environment.GetEnvironmentVariable("ENABLE_AUTO_MIGRATION") == "true")
{
    await ApplyMigrationsAsync(app);
    await EnsureSchemaUpdatesAsync(app);
}

// Initialize admin user from environment variable
await InitializeAdminUserAsync(app);

if (migrateOnly)
{
    app.Logger.LogInformation("MIGRATE_ONLY: migration tamamlandı, süreç sonlanıyor.");
    return;
}

// ÜRN-04: işletme ayarlarını (saat dilimi, KDV seti, para birimi) sürece uygula.
await ApplyBusinessSettingsAsync(app);

// Seed demo data in Development, or on a demo instance (DEMO_INSTANCE=true) with FORCE_DEMO_SEED / FORCE_DEMO_RESEED.
// OPS-16: demo olarak işaretlenmemiş kurulumda FORCE_DEMO_* açılışı durdurur (RESEED tüm iş verisini siler).
if (DemoSeedPolicy.ShouldSeed(app.Environment.EnvironmentName, Environment.GetEnvironmentVariable))
{
    await SeedDemoDataAsync(app);
}

var performanceSeedEnabled = Environment.GetEnvironmentVariable("PERFORMANCE_SEED_ENABLED");
if (PerformanceDataSeedOptions.ShouldRun(app.Environment.EnvironmentName, performanceSeedEnabled))
{
    await SeedPerformanceDataAsync(app);
}

static async Task ApplyMigrationsAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    
    try
    {
        // Veritabanı var mı kontrol et
        var canConnect = await context.Database.CanConnectAsync();
        var pendingMigrations = await context.Database.GetPendingMigrationsAsync();
        var appliedMigrations = await context.Database.GetAppliedMigrationsAsync();
        
        logger.LogInformation("Veritabani durumu - Baglanilabilir: {CanConnect}, Bekleyen migration: {PendingCount}, Uygulanan migration: {AppliedCount}", 
            canConnect, pendingMigrations.Count(), appliedMigrations.Count());
        
        // Veritabanında veri var mı kontrol et
        if (canConnect && app.Environment.IsDevelopment())
        {
            // Tablo sayilari sadece Development'ta loglanir — Production log aggregator'inda
            // alt-yetki operatorlerine semantik sema bilgisi sizdirmamak icin.
            try
            {
                var productCount = await context.Products.CountAsync();
                var categoryCount = await context.Categories.CountAsync();
                var warehouseCount = await context.Warehouses.CountAsync();

                // GUVENLIK: Tablo sayilari sema-fingerprint'i; Development'ta dahi Debug'a indirildi —
                // varsayilan log sink'lerinde gozukmez, gerektiginde elle acilir.
                logger.LogDebug("Veritabani veri sayilari - Urunler: {ProductCount}, Kategoriler: {CategoryCount}, Depolar: {WarehouseCount}",
                    productCount, categoryCount, warehouseCount);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Veri sayisi kontrol edilirken hata olustu (veritabani yeni olabilir)");
            }
        }
        
        // Sadece bekleyen migration varsa uygula
        if (pendingMigrations.Any())
        {
            logger.LogWarning("Bekleyen {Count} migration bulundu. Migration uygulanacak...", pendingMigrations.Count());
            await context.Database.MigrateAsync();
            logger.LogInformation("Migration'lar basariyla uygulandi");
        }
        else
        {
            logger.LogInformation("Bekleyen migration yok, veritabani guncel");
        }
        
    }
    catch (Exception ex)
    {
        // Migration basarisiz oldugunda host kalkmamali — yarim sema ile servis acmak
        // sonraki tum istekleri 500'e dusurur ve sessiz veri yazimi riski yaratir.
        logger.LogCritical(ex, "Migration uygulanirken kritik hata. Host baslatilmiyor.");
        throw;
    }
}

static async Task EnsureSchemaUpdatesAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();

    try
    {
        if (!await context.Database.CanConnectAsync()) return;

        await context.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID(N'[dbo].[AuditLogs]', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[AuditLogs] (
                    [Id] int NOT NULL IDENTITY,
                    [ActionType] int NOT NULL,
                    [EntityType] nvarchar(100) NOT NULL,
                    [EntityId] int NULL,
                    [EntityDescription] nvarchar(500) NULL,
                    [Username] nvarchar(100) NOT NULL,
                    [UserId] int NULL,
                    [IpAddress] nvarchar(45) NULL,
                    [Reason] nvarchar(1000) NULL,
                    [Details] nvarchar(max) NULL,
                    [Timestamp] datetime2 NOT NULL,
                    CONSTRAINT [PK_AuditLogs] PRIMARY KEY ([Id])
                );
            END

            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_AuditLogs_Timestamp' AND object_id = OBJECT_ID(N'[dbo].[AuditLogs]'))
                CREATE INDEX [IX_AuditLogs_Timestamp] ON [dbo].[AuditLogs] ([Timestamp]);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_AuditLogs_Username' AND object_id = OBJECT_ID(N'[dbo].[AuditLogs]'))
                CREATE INDEX [IX_AuditLogs_Username] ON [dbo].[AuditLogs] ([Username]);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_AuditLogs_Entity' AND object_id = OBJECT_ID(N'[dbo].[AuditLogs]'))
                CREATE INDEX [IX_AuditLogs_Entity] ON [dbo].[AuditLogs] ([EntityType], [EntityId]);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_AuditLogs_ActionType' AND object_id = OBJECT_ID(N'[dbo].[AuditLogs]'))
                CREATE INDEX [IX_AuditLogs_ActionType] ON [dbo].[AuditLogs] ([ActionType]);

            IF OBJECT_ID(N'[dbo].[RefreshTokens]', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[RefreshTokens] (
                    [Id] int NOT NULL IDENTITY,
                    [Token] nvarchar(128) NOT NULL,
                    [UserId] int NOT NULL,
                    [CreatedAt] datetime2 NOT NULL,
                    [ExpiresAt] datetime2 NOT NULL,
                    [RevokedAt] datetime2 NULL,
                    [ReplacedByToken] nvarchar(128) NULL,
                    [RevokedReason] nvarchar(500) NULL,
                    [CreatedByIp] nvarchar(45) NULL,
                    [RevokedByIp] nvarchar(45) NULL,
                    CONSTRAINT [PK_RefreshTokens] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_RefreshTokens_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [dbo].[Users] ([Id]) ON DELETE CASCADE
                );
            END

            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RefreshTokens_Token' AND object_id = OBJECT_ID(N'[dbo].[RefreshTokens]'))
                CREATE UNIQUE INDEX [IX_RefreshTokens_Token] ON [dbo].[RefreshTokens] ([Token]);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RefreshTokens_UserId' AND object_id = OBJECT_ID(N'[dbo].[RefreshTokens]'))
                CREATE INDEX [IX_RefreshTokens_UserId] ON [dbo].[RefreshTokens] ([UserId]);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_RefreshTokens_ExpiresAt' AND object_id = OBJECT_ID(N'[dbo].[RefreshTokens]'))
                CREATE INDEX [IX_RefreshTokens_ExpiresAt] ON [dbo].[RefreshTokens] ([ExpiresAt]);

            -- Audit High #3: per-user read state for broadcast notifications.
            -- PROD GUARANTEE: migrations are NOT auto-applied in production (see ENABLE_AUTO_MIGRATION),
            -- so this idempotent CREATE is what actually creates the table on prod boot.
            -- UserId FK is ON DELETE NO ACTION to avoid SQL Server multiple-cascade-paths
            -- (NotificationReads -> Notifications -> Users would form a second cascade path).
            IF OBJECT_ID(N'[dbo].[NotificationReads]', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[NotificationReads] (
                    [Id] int NOT NULL IDENTITY,
                    [NotificationId] int NOT NULL,
                    [UserId] int NOT NULL,
                    [ReadAt] datetime2 NOT NULL,
                    CONSTRAINT [PK_NotificationReads] PRIMARY KEY ([Id]),
                    CONSTRAINT [FK_NotificationReads_Notifications_NotificationId] FOREIGN KEY ([NotificationId]) REFERENCES [dbo].[Notifications] ([Id]) ON DELETE CASCADE,
                    CONSTRAINT [FK_NotificationReads_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [dbo].[Users] ([Id]) ON DELETE NO ACTION
                );
            END

            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_NotificationReads_NotificationId_UserId' AND object_id = OBJECT_ID(N'[dbo].[NotificationReads]'))
                CREATE UNIQUE INDEX [IX_NotificationReads_NotificationId_UserId] ON [dbo].[NotificationReads] ([NotificationId], [UserId]);
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_NotificationReads_UserId' AND object_id = OBJECT_ID(N'[dbo].[NotificationReads]'))
                CREATE INDEX [IX_NotificationReads_UserId] ON [dbo].[NotificationReads] ([UserId]);");

        // Not: DestinationWarehouseId kolonu, index ve FK zaten
        // 20251220230000_AddMissingSchemaElements migration'ı tarafından idempotent olarak ekleniyor.
        // Buradaki raw DDL kaldırıldı.

        await context.Database.ExecuteSqlRawAsync(@"
            IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[Users]') AND name = 'PermissionsJson')
                ALTER TABLE [Users] ADD [PermissionsJson] nvarchar(max) NULL;
            IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[Users]') AND name = 'LastLoginAt')
                ALTER TABLE [Users] ADD [LastLoginAt] datetime2 NULL;
            IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[Users]') AND name = 'CreatedById')
            BEGIN
                ALTER TABLE [Users] ADD [CreatedById] int NULL;
                ALTER TABLE [Users] ADD CONSTRAINT [FK_Users_Users_CreatedById] 
                    FOREIGN KEY ([CreatedById]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION;
                CREATE INDEX [IX_Users_CreatedById] ON [Users] ([CreatedById]);
            END");

        await context.Database.ExecuteSqlRawAsync(@"
            IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[StockMovements]') AND name = 'CreatedByUsername')
                ALTER TABLE [StockMovements] ADD [CreatedByUsername] nvarchar(100) NULL;
            IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[StockMovements]') AND name = 'IpAddress')
                ALTER TABLE [StockMovements] ADD [IpAddress] nvarchar(50) NULL;");

        await context.Database.ExecuteSqlRawAsync(@"
            IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[Users]') AND name = 'TelegramChatId')
                ALTER TABLE [Users] ADD [TelegramChatId] nvarchar(100) NULL;
            IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[Users]') AND name = 'TelegramNotificationsEnabled')
                ALTER TABLE [Users] ADD [TelegramNotificationsEnabled] bit NOT NULL DEFAULT 0;");

        // SalesOrders: yeni kolonlar (migration atlanmis eski Docker volume'lari icin idempotent)
        await context.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID(N'[dbo].[SalesOrders]', N'U') IS NOT NULL
            BEGIN
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[SalesOrders]') AND name = 'DeliveryAddress')
                    ALTER TABLE [dbo].[SalesOrders] ADD [DeliveryAddress] nvarchar(500) NULL;
                IF NOT EXISTS (SELECT * FROM sys.columns WHERE object_id = OBJECT_ID(N'[dbo].[SalesOrders]') AND name = 'FulfillmentStatus')
                    ALTER TABLE [dbo].[SalesOrders] ADD [FulfillmentStatus] int NOT NULL CONSTRAINT [DF_SalesOrders_FulfillmentStatus] DEFAULT ((0));
            END");

        await context.Database.ExecuteSqlRawAsync(@"
            IF OBJECT_ID(N'[dbo].[TelegramOutbox]', N'U') IS NULL
            BEGIN
                CREATE TABLE [dbo].[TelegramOutbox] (
                    [Id] bigint NOT NULL IDENTITY,
                    [ChatId] nvarchar(100) NOT NULL,
                    [Message] nvarchar(4000) NOT NULL,
                    [Status] int NOT NULL,
                    [AttemptCount] int NOT NULL,
                    [NextRetryAt] datetime2 NULL,
                    [LastError] nvarchar(1000) NULL,
                    [CreatedAt] datetime2 NOT NULL,
                    [SentAt] datetime2 NULL,
                    CONSTRAINT [PK_TelegramOutbox] PRIMARY KEY ([Id])
                );
            END
            IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_TelegramOutbox_Status_NextRetryAt_CreatedAt' AND object_id = OBJECT_ID(N'[dbo].[TelegramOutbox]'))
                CREATE INDEX [IX_TelegramOutbox_Status_NextRetryAt_CreatedAt] ON [dbo].[TelegramOutbox] ([Status], [NextRetryAt], [CreatedAt]);");

        // GUVENLIK/Hijyen: Idempotent ALTER TABLE her boot'ta calisir; "completed" mesaji
        // konteyner restart'larda log gurultusu yaratiyordu — Debug'a indirildi.
        logger.LogDebug("Schema updates completed successfully");
    }
    catch (Exception ex)
    {
        // Idempotent ALTER TABLE'lar basarisizsa sema tutarsiz — host'u acmak yerine
        // fail-fast yap ki orchestrator yeniden baslatsin.
        logger.LogCritical(ex, "Schema updates sirasinda kritik hata. Host baslatilmiyor.");
        throw;
    }
}

static async Task SeedDemoDataAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var seeder = scope.ServiceProvider.GetRequiredService<IDemoDataSeeder>();
    await seeder.SeedAsync();
}

static async Task SeedPerformanceDataAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var seeder = scope.ServiceProvider.GetRequiredService<IPerformanceDataSeeder>();
    var options = PerformanceDataSeedOptions.FromEnvironment(Environment.GetEnvironmentVariable);
    await seeder.SeedAsync(options);
}

static async Task InitializeAdminUserAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var adminInitService = scope.ServiceProvider.GetRequiredService<IAdminInitializationService>();
    await adminInitService.InitializeAdminUserAsync();
}

app.Run();

static async Task ApplyBusinessSettingsAsync(WebApplication app)
{
    try
    {
        using var scope = app.Services.CreateScope();
        var settings = await scope.ServiceProvider.GetRequiredService<IBusinessSettingsService>().GetAsync();
        BusinessSettingsRuntime.Apply(settings);
        app.Logger.LogInformation(
            "İşletme ayarları uygulandı: {Offset}, KDV {Vat}, {Currency}",
            EstokDemo.Core.TurkeyTime.FormatOffset(settings.UtcOffsetMinutes),
            string.Join("/", settings.VatRates),
            settings.CurrencyCode);
    }
    catch (Exception ex)
    {
        // Migration uygulanmamış kurulum: varsayılanlarla devam (Türkiye, %0/1/10/20, ₺).
        app.Logger.LogWarning(ex, "İşletme ayarları okunamadı; varsayılanlar kullanılıyor.");
    }
}
