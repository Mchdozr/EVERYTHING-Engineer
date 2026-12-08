# GlastokDemo - Stok Yönetim Sistemi

[![.NET CI](https://github.com/Mchdozr/GlastokDemo/actions/workflows/dotnet-ci.yml/badge.svg?branch=main)](https://github.com/Mchdozr/GlastokDemo/actions/workflows/dotnet-ci.yml)

Modern ve kapsamlı bir stok yönetim sistemi. Blazor Server ve ASP.NET Core Web API kullanılarak geliştirilmiştir.

**CI/CD:** `main` push → build+test; testler geçince sunucuda otomatik `git pull` + Docker prod deploy (`DEPLOY.md` → GitHub Secrets).

## 🚀 Özellikler

### Temel Özellikler
- ✅ **Ürün Yönetimi**: Ürün ekleme, düzenleme, silme ve arama
- ✅ **Kategori Yönetimi**: Ürünleri kategorilere göre organize etme
- ✅ **Depo Yönetimi**: Çoklu depo desteği
- ✅ **Stok Hareketleri**: Stok giriş/çıkış işlemleri takibi
- ✅ **Barkod Desteği**: Barkod ile hızlı ürün arama

### Raporlama ve Analiz
- 📊 **Stok Raporları**: Mevcut stok seviyeleri ve düşük stok uyarıları
- 📈 **Satış Trendleri**: Tarih bazlı satış analizleri
- 🏆 **En Çok Satanlar**: Top N ürün raporu
- 💰 **Kârlılık Analizi**: Ürün bazlı kârlılık raporları
- ⏰ **Stok Yaşlandırma**: Stokta kalan ürünlerin yaş analizi

### Gelişmiş Özellikler
- 🌐 **Web Scraping**: Ledarabul.com'dan otomatik ürün içe aktarma
- 📱 **Responsive Tasarım**: Mobil uyumlu modern arayüz
- 🔍 **Gelişmiş Arama**: Ürün adı, kod ve barkod ile arama

## 🛠️ Teknolojiler

- **Backend**: ASP.NET Core 10 Web API
- **Frontend**: Blazor Server
- **Veritabanı**: SQL Server / LocalDB
- **ORM**: Entity Framework Core
- **Web Scraping**: HtmlAgilityPack
- **UI Framework**: Bootstrap 5

## 📋 Gereksinimler

- .NET 10 SDK
- SQL Server / LocalDB
- Visual Studio 2022 veya Visual Studio Code

## 🔧 Kurulum

1. **Repository'yi klonlayın**
   ```bash
   git clone https://github.com/kullaniciadi/glastok-demo.git
   cd glastok-demo
   ```

2. **Veritabanı bağlantı string'ini ayarlayın**
   
   `EstokDemo.API/appsettings.json` dosyasında ConnectionString'i güncelleyin:
   ```json
   {
     "ConnectionStrings": {
       "DefaultConnection": "Server=(localdb)\\mssqllocaldb;Database=GlastokDemoDb;Trusted_Connection=true;MultipleActiveResultSets=true"
     }
   }
   ```

3. **Veritabanı migration'larını çalıştırın**
   ```bash
   cd EstokDemo.API
   dotnet ef database update
   ```

4. **API'yi çalıştırın**
   ```bash
   cd EstokDemo.API
   dotnet run
   ```
   API varsayılan olarak `http://localhost:5015` adresinde çalışacaktır.

5. **Blazor uygulamasını çalıştırın**
   ```bash
   cd EstokDemo.Blazor
   dotnet run
   ```
   Blazor uygulaması varsayılan olarak `http://localhost:5000` adresinde çalışacaktır.

## 📁 Proje Yapısı

```
GlastokDemo/
├── EstokDemo.API/          # Web API projesi
│   ├── Controllers/        # API controller'ları
│   ├── Services/           # İş mantığı servisleri
│   └── Program.cs          # API başlangıç dosyası
├── EstokDemo.Blazor/       # Blazor Server uygulaması
│   ├── Components/         # Razor component'leri
│   │   ├── Pages/         # Sayfa component'leri
│   │   └── Layout/        # Layout component'leri
│   └── wwwroot/           # Statik dosyalar
├── EstokDemo.Core/         # Domain katmanı
│   ├── Entities/          # Entity modelleri
│   ├── DTOs/              # Data Transfer Objects
│   └── Interfaces/         # Repository interface'leri
├── EstokDemo.Infrastructure/ # Veri erişim katmanı
│   ├── Data/              # DbContext
│   ├── Repositories/      # Repository implementasyonları
│   └── Migrations/        # EF Core migration'ları
└── EstokDemo.Shared/      # Paylaşılan servisler
    └── Services/          # API client servisleri
```

## 🔐 Güvenlik Notları

- `appsettings.Development.json` dosyası `.gitignore`'a eklenmiştir
- Production ortamında güvenli bağlantı string'leri kullanın
- API endpoint'lerini production'da authentication ile koruyun

## 📝 Kullanım

### Ürün Ekleme
1. "Ürünler" menüsünden "Yeni Ürün Ekle" butonuna tıklayın
2. Ürün bilgilerini doldurun (kod, ad, fiyat, kategori vb.)
3. Kaydet butonuna tıklayın

### Stok Hareketi
1. "Stok Hareketleri" menüsünden "Yeni Hareket" butonuna tıklayın
2. Ürün seçin veya barkod ile arayın
3. Depo, miktar ve hareket tipini (Giriş/Çıkış) seçin
4. Kaydet butonuna tıklayın

### Web Scraping ile Ürün İçe Aktarma
1. "Ürünler" sayfasında scraper özelliğini kullanın
2. Ledarabul.com ürün URL'sini girin
3. Ürün bilgilerini önizleyin ve içe aktarın

## 🤝 Katkıda Bulunma

Bu proje private bir repository'dir. Katkılar için lütfen repository sahibi ile iletişime geçin.

## 📄 Lisans

Bu proje özel bir projedir. Tüm hakları saklıdır.

## 👥 Geliştiriciler

- Proje geliştirici ekibi

## 📞 İletişim

Sorularınız için lütfen issue açın veya repository sahibi ile iletişime geçin.

---

**Not**: Bu proje geliştirme aşamasındadır. Production kullanımı için ek güvenlik önlemleri alınmalıdır.

