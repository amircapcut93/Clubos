# Alpha Locker Wall (v3.1.0) — راهنمای ادغام با ClubOS

این سند وضعیت ادغام رابط کاربری نهایی انتخاب‌شده (`clubos-ui-alpha-locker-wall.html`، نسخه `3.1.0`) را روی مخزن `amircapcut93/Clubos` و پوشه گوگل درایو `ClubOS_AlphaFitnessGym` ثبت می‌کند.

## ۱. فایل‌های ادغام‌شده

- `ui-packs/clubos-ui-alpha-locker-wall.html` — نسخه نهایی، خودنگهدار و تست‌شده (۲۵۵ کیلوبایت، ۱۲ ماژول داخلی جاوااسکریپت، بدون وابستگی به بیلد)
- `ui-packs/active.html` — کپی دقیق فایل فعال برای بارگذاری سریع در `ui-packs/`
- `docs/ui-integration/alpha-locker-wall-integration.md` — همین مستند تطبیق API و سخت‌افزار

## ۲. اصلاحات دقیق اعمال‌شده روی فایل اصلی

1. **تطبیق توپولوژی واقعی ۶ برد ESP8266 (`16+16+12+16+16+8 = 84` کمد)**
   - در فایل اولیه، ۸۴ کمد به‌صورت ۶ برد ۱۴تایی تقسیم شده بود.
   - در نسخه `3.1.0` با `BOARD_LAYOUT` به نگاشت واقعی آلفا فیتنس اصلاح شد:
     - برد ۱ (`192.168.1.201`): کمدهای `1–16` (۱۶ عدد)
     - برد ۲ (`192.168.1.202`): کمدهای `17–32` (۱۶ عدد)
     - برد ۳ (`192.168.1.203`): کمدهای `33–44` (۱۲ عدد)
     - برد ۴ (`192.168.1.204`): کمدهای `45–60` (۱۶ عدد)
     - برد ۵ (`192.168.1.205`): کمدهای `61–76` (۱۶ عدد)
     - برد ۶ (`192.168.1.206`): کمدهای `77–84` (۸ عدد، `VIP`)
   - محاسبه شماره پورت (`port(no)`)، دیوار کمدها (`PARTS.wall`)، بهره‌وری بردها در گزارش مالی (`PARTS['fin-board']`)، جدول سخت‌افزار (`PARTS['hw-boards']`) و لاگ زنده درایور همگی از `BOARD_LAYOUT` می‌خوانند.

2. **شناسه واقعی سخت‌افزارهای جایگزین برنا (VID/PID)**
   - رله دربازکن USB (Devantech): `USB VID_04D8&PID_FFEE`
   - اسکنر اثر انگشت (Digent IZZIX): `USB VID_1053&PID_0100`
   - ریدر کارت RFID / Mifare: `COM3 · CP210x 10C4:EA60 / 0471:0222`
   - ترمینال ورودی ZKTeco: `192.168.1.101:4370`
   - سیستم پذیرش: `192.168.1.100` · گیت‌وی: `192.168.1.1`

3. **آداپتور دوحالته `Core` + `window.ClubOSAdapter`**
   - در حالت `file://` خودکار با داده‌های نمایشی فارسی کار می‌کند.
   - روی `http://127.0.0.1:<port>` یا `localhost` به‌صورت خودکار از `location.origin` استفاده می‌کند.
   - برای اتصال اولیه، ابتدا `GET /api/health` و در صورت نبود آن `GET /api/v1/health` را می‌خواند.
   - برای دریافت snapshot، ابتدا `GET /api/ui/snapshot` و در صورت نبود آن `GET /api/bootstrap` را می‌خواند.
   - شیء استاندارد `window.ClubOSAdapter` (`version`, `manifest`, `boardLayout`, `live`, `base`, `connect`, `send`, `getSnapshot`) در دسترس میزبان WebView2 است.

## ۳. جدول تطبیق مسیرهای `#clubos-ui-manifest` با بک‌اند فعلی ClubOS

| عملیات در `alpha-locker-wall` | مسیر در مانیفست | معادل فعلی در ClubOS (.NET 8) | وضعیت |
| :--- | :--- | :--- | :--- |
| بررسی سلامت هسته | `GET /api/health` | `GET /api/v1/health` | سازگار با Fallback خودکار |
| دریافت وضعیت اولیه | `GET /api/ui/snapshot` | `GET /api/bootstrap` | سازگار با Fallback خودکار |
| باز کردن قفل کمد | `POST /api/lockers/{no}/open` | `POST /api/v1/lockers/{number}/open` | نیازمند Alias یا آداپتور در C# |
| غیرفعال/فعال کمد | `POST /api/lockers/{no}/disable` و `enable` | `POST /api/lockers/{number}/toggle-fault` | نیازمند پشتیبانی `note` |
| ثبت ورود / خروج | `POST /api/visits` و `POST /api/visits/{v}/checkout` | `POST /api/v1/attendance/checkin` و `POST /api/members/{id}/checkout` | نیازمند Route Adapter در C# |
| خروج گروهی (> ۴ ساعت) | `POST /api/visits/checkout-many` | `POST /api/v1/lockers/bulk-checkout` | نیازمند نگاشت payload |
| ثبت‌نام / تمدید عضو | `POST /api/members` و `POST /api/members/{m}/renew` | `POST /api/members` و `POST /api/members/{id}/renew` | آماده |
| پرداخت ترکیبی / استرداد | `POST /api/payments/split` و `POST /api/refunds` | `POST /api/v1/payments` و `POST /api/v1/subscriptions/{id}/refund` | نیازمند آداپتور |
| بستن صندوق روزانه | `POST /api/cash/close` | `GET /api/v1/finance/daily-close` | نیازمند Endpoint ثبت شمارش نقدی |
| تشخیص سخت‌افزار | `POST /api/hardware/scan` | `GET /api/v1/hardware/discovery` | نیازمند آداپتور |
| دستیار هوشمند و MCP | `POST /api/assistant/chat` و `POST /mcp` | `POST /api/assistant/chat` و `POST /mcp` | آماده |

## ۴. خط قرمزهای رعایت‌شده

- `LegacyBlazorView` (`src/ClubOS.Desktop/Components/*`) دست‌نخورده باقی مانده است.
- هیچ فایل بیلدشده‌ای در `src/ClubOS.Desktop/wwwroot-react/*` کامیت نشده است.
- زمان‌بندی ضد هنگ بردهای ESP8266 (`1500ms` timeout, `1500ms` debounce, `60ms` spacing) در `ResilientWifiLockerController.cs` تغییر نکرده است.
- هیچ کلید API، پسورد یا فایل حساس دیتابیس بارنا آپلود یا کامیت نشده است.

## ۵. نتایج راستی‌آزمایی

- اعتبار JSON مانیفست (`clubos-ui-manifest/1` نسخه `3.1.0`): **موفق** (`boardLayout: [16,16,12,16,16,8]`, مجموع `84`)
- بررسی سینتکس جاوااسکریپت (`node --check` روی تجمیع ۱۲ ماژول داخلی): **موفق (۰ خطا)**
- تست نگاشت یکتای ۸۴ کمد (`BOARD_LAYOUT`): **موفق** (`#1->B1P1`، `#16->B1P16`، `#33->B3P1`، `#44->B3P12`، `#77->B6P1`، `#84->B6P8`)
- تست بیلد `.NET 8` (`dotnet build` / `dotnet test`) و تست سخت‌افزار واقعی: **در محیط ویندوز باشگاه انجام شود** (در این محیط سندباکس لینوکسی .NET SDK و سخت‌افزار متصل وجود ندارد).
