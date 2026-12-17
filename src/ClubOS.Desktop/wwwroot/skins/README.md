# راهنمای طراحی و تعویض پوسته (UI Skin System) در ClubOS

رابط کاربری `ClubOS` به‌صورت کاملاً جدا از منطق کسب‌وکار (`ClubOS.Application` / `ClubOS.Infrastructure`) طراحی شده است تا هر طراح یا ایجنت هوش مصنوعی بتواند ظاهر برنامه را بدون تغییر در کدهای دیتابیس، کمدها یا سرویس‌ها بازطراحی کند.

## ساختار پوسته‌ها
هر پوسته یک فایل CSS مستقل درون مسیر زیر است:
- `src/ClubOS.Desktop/wwwroot/skins/<skin-key>.css`

پوسته‌های آماده فعلی:
| کلید پوسته (`ActiveSkinKey`) | نام نمایشی | تم پایه | رنگ تاکیدی |
|---|---|---|---|
| `alpha-dark` | آلفا دارک متالیک (پیش‌فرض) | Dark | `#00E5A0` |
| `obsidian-orange` | ابسیدین ورزشی نارنجی | Dark | `#FF6B2C` |
| `midnight-gold` | نیمه‌شب طلایی لوکس | Dark | `#EAB308` |
| `arctic-light` | آرکتیک روشن پذیرش | Light | `#059669` |

## نحوه ساخت پوسته جدید توسط ایجنت دیگر (در ۲ دقیقه)
1. یک فایل جدید مثلاً `src/ClubOS.Desktop/wwwroot/skins/my-custom-skin.css` بسازید و متغیرهای `--club-*` را زیر `body[data-skin="my-custom-skin"]` تعریف کنید:
   - `--club-bg`, `--club-surface`, `--club-surface-2`, `--club-border`
   - `--club-accent`, `--club-secondary`, `--club-warning`, `--club-danger`
   - `--club-text`, `--club-muted`, `--club-radius`
2. کلید جدید را به فهرست `SkinCatalog.AvailableSkins` در `src/ClubOS.Desktop/Services/SkinCatalog.cs` اضافه کنید.
3. از صفحه **برندینگ و تنظیمات (`/settings`)** روی کارت پوسته کلیک کرده و ذخیره کنید؛ پوسته بدون ری‌استارت فوراً اعمال می‌شود.

## جداسازی کامل UI از منطق
- **منطق و دیتابیس:** `ClubOS.Core`, `ClubOS.Application`, `ClubOS.Infrastructure`, `ClubOS.Hardware`
- **پوسته‌ها و استایل‌ها:** `ClubOS.Desktop/wwwroot/css/clubos.css` + `ClubOS.Desktop/wwwroot/skins/*.css`
- **صفحات نمایشی:** `ClubOS.Desktop/Components/Pages/*.razor` (فقط به اینترفیس‌های `IReceptionService`, `IReportsService`, `IBrandSettingsService`, `IBackupService` وابسته هستند و با جایگزینی Razor یا Skin هیچ خطایی در لایه داده ایجاد نمی‌شود).
