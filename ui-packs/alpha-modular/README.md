# معماری ماژولار رابط کاربری ClubOS (`alpha-modular`)

این پوشه منبع اصلی و ماژولار رابط کاربری پذیرش آلفا فیتنس است و برای رزولوشن همین لپ‌تاپ (`1920×1080 @ 125%` = نمای `1536×784`) بهینه شده است.

## ساختار پوشه‌ها
- `manifest.json` — تعریف مسیرهای API، فهرست ماژول‌ها، لایه‌های CSS و تنظیمات بیلد
- `shell.html` — اسکلت HTML برنامه
- `styles\`
  - `00-tokens.css` — رنگ‌ها، فونت‌ها، پوسته‌ها و تم تیره/روشن
  - `01-base-layout.css` — چیدمان پایه، ریل جانبی، نوار فرمان و اجزای مشترک
  - `02-desk-wall.css` — صفحه پذیرش، دیوار ۸۴ کمد و بازرس کمد
  - `03-join-layers.css` — ثبت عضو، رسید، اثر انگشت، پنجره ورود `#gate` و اعلان‌ها
  - `04-finance-hw-settings.css` — مالی، نمودارها، دستگاه‌ها، تنظیمات و چاپ
  - `05-laptop-1080p-125.css` — بهینه‌سازی اختصاصی لپ‌تاپ `1920×1080 @ 125%` (همه ۸۴ کمد بدون اسکرول عمودی)
- `modules\` — ۱۳ ماژول مستقل JS (`01-core.js` تا `11b-plugin-api.js` و `12-boot.js`)
- `plugins\` — افزونه‌های دلخواه شما همراه با `plugins.json` برای کنترل ترتیب و فعال/غیرفعال‌سازی

## ساخت و همگام‌سازی خودکار
```powershell
cd C:\ClubOS
.\scripts\Build-AlphaWall.ps1          # ساخت تکی + بررسی سینتکس + همگام‌سازی آینه‌ها
.\scripts\Build-AlphaWall.ps1 -Watch   # ساخت خودکار پس از هر ذخیره فایل
```

## API عمومی برای افزونه‌ها (`window.ClubOS` — نسخه ۲ / فاز ۰)
هر فایل `.js` در `plugins\` در هر دو حالت باندل تک‌فایلی و `index.html` ماژولار با ایزوله‌سازی خطا بارگذاری می‌شود و بدون دست‌کاری کد هسته به امکانات زیر دسترسی دارد:
- **ثبت و ایزوله‌سازی**: `ClubOS.registerPlugin(meta, initFn)`، `ClubOS.storage(pluginId)`، `ClubOS.getRole()`، `ClubOS.setRole(role)`، `ClubOS.plugins`
- **رویدادها (Event Bus)**: `ClubOS.on(event, fn)`، `ClubOS.once(event, fn)`، `ClubOS.off(event, fn)`، `ClubOS.emit(event, payload)`
- **نقاط تزریق UI (Slots)**: `ClubOS.registerSlot(slot, id, fn, opts)`، `ClubOS.unregisterSlot(slot, id)`، `ClubOS.registerFileTab(id, title, renderFn)`
- **توسعه ساختار**: `ClubOS.registerPage`، `ClubOS.registerPart`، `ClubOS.registerAction`، `ClubOS.registerMenu`، `ClubOS.registerIcon`، `ClubOS.addNavItem`، `ClubOS.addQuickCommand`، `ClubOS.registerSkin`
- **ابزارها و کمکی‌ها**: `ClubOS.run`، `ClubOS.undo`، `ClubOS.checkIn`، `ClubOS.paint`، `ClubOS.refresh`، `ClubOS.toast`، `ClubOS.dlg`، `ClubOS.go`، `ClubOS.getSnapshot()`، `ClubOS.helpers`

فهرست کامل Slotها و رویدادها در `plugins\README.md` آمده است.
