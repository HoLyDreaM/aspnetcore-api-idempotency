# AspNetCore API Idempotency

HTTP `Idempotency-Key` ile güvenli sipariş oluşturma örneği (.NET 8, Clean Architecture).

**Proje kökü:** `aspnetcore-api-idempotency/` (`d:\SoftWare\aspnetcore-api-idempotency`)

## Özellikler

| Alan | Açıklama |
|------|----------|
| Endpoint | `POST /api/orders` |
| Headers | `Idempotency-Key` (1–128, `A-Z a-z 0-9 . _ - :`), `X-Tenant-Id` (1–64, `A-Z a-z 0-9 _ -`) |
| Body | `customerCode` (max 64), `amount` (> 0), `currency` (3 harf) — DataAnnotations runtime doğrulama |
| İlk başarı | `201` + sipariş DTO |
| Replay | Aynı status/body (Completed kayıt) |
| Hash çakışması | `409` ProblemDetails |
| Eşzamanlı işlem | `425 Too Early` + `Retry-After: 1` + `recordId` |
| Eksik/geçersiz header veya body | `400` ProblemDetails |

## Mimari özet

```
Api → Application → Domain
                ↘
            Infrastructure
```

- **Domain:** `Order`, `IdempotencyRecord`, durum enum
- **Application:** `CreateOrderHandler`, `IIdempotencyService`, SHA-256 istek özeti
- **Infrastructure:** EF Core, insert-first + unique index, retention hosted service, meter
- **Api:** Minimal API + endpoint filter (header doğrulama)

## Sözleşme (TTL / key / scope)

| Ayar | Varsayılan | Anlamı |
|------|------------|--------|
| `TtlHours` | 24 | Kayıt `ExpiresAt` süresi |
| `RetentionDays` | 7 | Temizlik eşiği |
| `KeyMaxLength` | 128 | Anahtar üst sınırı |
| `CleanupIntervalMinutes` | 60 | Retention döngüsü |
| `ProcessingTimeoutMinutes` | 5 | Takılı Processing → Failed |
| `UseSqliteFallback` | false | `true` ise SQLite (LocalDB yerine) |
| Scope | `orders:{tenantId}` | Unique anahtar alanı `(Scope, IdempotencyKey)` |

İstek özeti (hash): normalize edilmiş `customerCode`, `amount` (2 ondalık), `currency` → SHA-256 hex (64).

## Kurulum

Önkoşullar: .NET 8 SDK, SQL Server LocalDB (varsayılan).

```powershell
cd d:\SoftWare\aspnetcore-api-idempotency
dotnet restore
dotnet build
dotnet run --project src\AspNetCoreApiIdempotency.Api
```

Bağlantı dizesi örneği: `src/AspNetCoreApiIdempotency.Api/appsettings.Example.json`  
Geliştirme: `appsettings.Development.json` (secret yok; LocalDB placeholder).

### SQLite fallback

LocalDB yoksa `Idempotency:UseSqliteFallback` = `true` ve `ConnectionStrings:Default` = `Data Source=idempotency.db` verin. Varsayılan üretim yolu LocalDB/SQL Server’dır; SQLite yalnızca geliştirme/test içindir.

## curl örnekleri

Sunucu: `https://localhost:7xxx` (launchSettings portuna göre güncelleyin).

### İlk oluşturma (201)

```bash
curl -k -X POST https://localhost:5001/api/orders ^
  -H "Content-Type: application/json" ^
  -H "Idempotency-Key: order-001" ^
  -H "X-Tenant-Id: tenant-a" ^
  -d "{\"customerCode\":\"CUST-1\",\"amount\":100.50,\"currency\":\"TRY\"}"
```

### Replay (aynı yanıt)

Aynı header ve body ile tekrar POST → aynı `201` gövdesi, tek sipariş kaydı.

### Hash çakışması (409)

Aynı `Idempotency-Key`, farklı `amount` → `409 Conflict`.

### Eşzamanlı işlem (425)

Aynı anahtar ile eşzamanlı isteklerde biri `201`, diğeri `425 Too Early` (`Retry-After: 1`, gövdede `recordId`) veya tamamlandıktan sonra replay olabilir. Sunucu bekletmez.

### Eksik header (400)

`Idempotency-Key` veya `X-Tenant-Id` yoksa → `400`.

## 7 adım haritası

1. Header doğrula (filter) → geçersizse `400`
2. Scope + SHA-256 hash hesapla
3. Tek DB transaction başlat
4. Idempotency kaydı insert-first; unique ihlali → mevcut kaydı oku
5. `Began` ise Order ekle → `Complete`; hata → Order silinir + `Fail` (Failed kayıtta orphan Order yok)
6. Sonuca göre `201` / replay / `409` / `425`
7. Retention hosted service süresi dolmuş kayıtları temizler; takılı Processing’i Failed yapar

## Test

```powershell
cd d:\SoftWare\aspnetcore-api-idempotency
dotnet test
```

Integration testler `WebApplicationFactory` + SQLite in-memory kullanır (LocalDB gerekmez).

## Meter

`AspNetCoreApiIdempotency.Idempotency`: `began`, `replay`, `in_progress`, `hash_conflict`, `bad_request`, `orders.created`, `cleanup.deleted`

## Güvenlik notları

- Secret commit edilmez; örnek ayar dosyaları placeholder kullanır
- Production’da ProblemDetails stack trace içermez
- Yanıt gövdesinde token/PII tutulmaz (sipariş DTO: id, tenant, müşteri kodu, tutar, para birimi, tarih)

### Kimlik doğrulama (demo — bilinçli eksik)

Bu örnek **kimlik doğrulama içermez**. `X-Tenant-Id` istemci tarafından gönderilir ve sunucu tarafında yalnızca biçim doğrulanır (eğitim amaçlı).

**Üretimde zorunlu:**

- Tenant kimliği JWT/claim’den gelmeli; istemci header’ına güvenilmemeli
- AuthN + AuthZ + rate limiting uygulanmalı
- `ResponseBody` bu demoda düz JSON saklanır; üretimde şifreleme, minimize etme veya ayrı blob deposu tercih edilmeli

## İlgili Makale

[ASP.NET Core API’lerde Idempotency: 7 Adımda Çift İşlemi Önleme](https://www.mehmet-ozdemir.com.tr/asp-net-core-apilerde-idempotency-7-adimda-cift-islemi-onleme/)

## Yazar

Mehmet Özdemir

Web Sitesi: [https://www.mehmet-ozdemir.com.tr/](https://www.mehmet-ozdemir.com.tr/)

## Lisans

MIT
