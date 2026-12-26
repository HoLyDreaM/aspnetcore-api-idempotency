# Changelog

## 1.0.3 — 2026-12-26

- İlgili makale bağlantıları blogdaki güncel adreslerle değiştirildi

## 1.0.2 — 2026-09-16

- Proje `Blog-Makale/aspnetcore-api-idempotency` altına taşındı (workspace görünürlüğü)

## 1.0.1 — 2026-09-16

- Fail yolunda Order silinip ardından `Fail` commit edilir; Failed kayıtta orphan Order kalmaz
- `CreateOrderRequest` DataAnnotations Minimal API’de runtime doğrulanır (geçersiz body → 400)
- `X-Tenant-Id` karakter whitelist (`A-Z a-z 0-9 _ -`); ihlal → 400
- Testler: Processing seed ile 425 + `Retry-After` + `recordId`; retention stuck Processing → Failed
- README: demo auth yok uyarısı (tenant claim / rate limit / ResponseBody prod notları)

## 1.0.0 — 2026-09-16

- İlk sürüm: `POST /api/orders` idempotent sipariş API’si
- Domain: `Order`, `IdempotencyRecord` (UNIQUE Scope + IdempotencyKey)
- Application: `CreateOrderHandler`, SHA-256 istek özeti, tek transaction
- Infrastructure: EF Core SQL Server LocalDB, retention hosted service, meter
- Integration testler (WebApplicationFactory + SQLite fallback)
- Türkçe README ve örnek yapılandırma dosyaları
