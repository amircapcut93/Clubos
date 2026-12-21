# ClubOS Skin Pack — بسته مستقل طراحی و تعویض پوسته

این پوشه **۱۰۰٪ مستقل از سورس کد `.NET` و منطق برنامه** است. می‌توانید کل پوشه `skin-pack` را در اختیار هر ایجنت هوش مصنوعی یا طراح UI دیگری بگذارید تا آزادانه رنگ‌ها، استایل‌ها، انیمیشن‌ها، افکت شیشه‌ای/متالیک، فونت، سایه‌ها و پوسته‌های جدید را ویرایش یا اضافه کند. در پایان، فقط کافی است همین پوشه را برگردانید تا به‌صورت دقیق در پروژه جایگزین و بیلد شود.

---

## فایل‌های داخل این بسته

| فایل | کاربرد | مسیر جایگزینی در پروژه اصلی (`C:\ClubOS`) |
|---|---|---|
| `index.css` | هسته اصلی پوسته‌ها (`alpha-dark`, `obsidian-orange`, `midnight-gold`, `arctic-light`)، پنل‌های `hw-*`، کارت‌های کمد `lk-anodized*`، چراغ‌های LED و اسکرول‌بارها | `src/ClubOS.WebUI/src/styles/index.css` |
| `custom.css` | استایل‌های اضافی/اختصاصی بدون نیاز به کامپایل مجدد | `src/ClubOS.WebUI/public/custom/custom.css` |
| `tailwind.config.js` | نگاشت رنگ‌ها و فونت‌های Tailwind به متغیرهای CSS (`--club-*`) | `src/ClubOS.WebUI/tailwind.config.js` |
| `skins-meta.json` | فهرست و مشخصات پوسته‌ها (برای نمایش در صفحه تنظیمات و ظاهر) | آرایه `SKINS` در `src/ClubOS.WebUI/src/types/clubos.ts` |
| `branding/` | لوگوهای رسمی باشگاه (SVG و PNG شفاف) | `src/ClubOS.WebUI/public/branding/` |
| `preview.html` | **پیش‌نمایش زنده بدون نیاز به بیلد!** فقط کافی است آن را در مرورگر باز کنید و بعد از هر ویرایش CSS، Refresh بزنید | (فقط برای پیش‌نمایش؛ جایگزین نمی‌شود) |

---

## قوانین مهم برای ایجنت طراح (حتماً رعایت شود)

1. **خطوط `@tailwind base;`, `@tailwind components;`, `@tailwind utilities;` را در بالای `index.css` حذف نکنید.**
2. **نام متغیرهای اصلی `--club-*` را حفظ کنید** تا کل برنامه (صفحات اعضا، گزارش‌ها، پذیرش، مودال‌ها و پنل‌ها) خودکار با پوسته جدید هماهنگ شود:
   - `--club-bg`, `--club-surface`, `--club-surface-2`, `--club-recessed`
   - `--club-border`, `--club-border-strong`
   - `--club-text`, `--club-muted`
   - `--club-primary`, `--club-primary-rgb` *(مهم: حتماً سه عدد جدا با کاما مثل `0, 229, 160` باشد برای شفافیت Tailwind)*
   - `--club-secondary`, `--club-secondary-rgb`
   - `--club-ok`, `--club-warning`, `--club-danger`, `--club-shadow`, `--club-is-dark`
3. **نام کلاس‌های زیر را تغییر ندهید (می‌توانید ظاهرشان را هر طور خواستید عوض کنید):**
   - سطوح و دکمه‌ها: `.hw-panel`, `.hw-recessed`, `.hw-btn-primary`, `.hw-btn-ink`, `.hw-btn-ghost`
   - پنل‌ها و منو: `.v4-panel`, `.v4-panel-soft`, `.v4-board-panel`, `.v4-nav-pill`, `.v4-nav-pill--active`
   - کارت‌های ۵گانه کمد: `.lk-anodized`, `.lk-anodized--Available`, `.lk-anodized--Occupied`, `.lk-anodized--Overdue`, `.lk-anodized--Reserved`, `.lk-anodized--Disabled`
   - چراغ‌های وضعیت: `.lk-led-bezel`, `.lk-led-dot`, `.lk-led-dot--Available`, `.lk-led-dot--Occupied`, `.lk-led-dot--Overdue`, `.lk-led-dot--Reserved`, `.lk-led-dot--Disabled`
   - اعداد هم‌عرض فارسی: `.tnum`
4. **جهت صفحه همیشه `RTL` (`dir="rtl"`) و فونت پیش‌فرض `Vazirmatn` بماند.**
5. **برای ساخت پوسته جدید:**
   - یک بلاک `[data-skin="my-new-skin"] { ... }` به `index.css` اضافه کنید.
   - یک آبجکت با همان `key` به `skins-meta.json` اضافه کنید.
6. **اگر پوسته روشن (`dark: false`) ویرایش یا اضافه می‌کنید،** استایل‌های کنتراست روشن کارت‌های کمد (`.lk-anodized--*`) و دکمه‌های داخل آن را هم زیر `[data-skin="<key>"]` تنظیم کنید.

---

## متن آماده برای دادن به ایجنت دیگر

> «این پوشه بسته پوسته مستقل برنامه ClubOS است. لطفاً اول `AGENT_README.md` را بخوان و قوانین نام متغیرها و کلاس‌ها را رعایت کن. فقط فایل‌های `index.css`، `custom.css`، `tailwind.config.js` و `skins-meta.json` را (و در صورت نیاز لوگوهای داخل `branding/`) تغییر بده و نتیجه را با `preview.html` در مرورگر چک کن. تغییرات دلخواه من: ...»

---

## روش جایگزینی نهایی توسط ایجنت اصلی

بعد از برگشت پوشه `skin-pack` ویرایش‌شده:
1. کپی فایل‌های `index.css`، `custom.css`، `tailwind.config.js` و در صورت تغییر `branding/*` به مسیرهای جدول بالا.
2. به‌روزرسانی آرایه `SKINS` در `src/ClubOS.WebUI/src/types/clubos.ts` مطابق `skins-meta.json`.
3. اجرای `npx tsc --noEmit && npm run build` در `src/ClubOS.WebUI/`.
4. همگام‌سازی (`robocopy /MIR`) خروجی `src/ClubOS.Desktop/wwwroot-react` به `publish/ClubOS-App/wwwroot-react` (بدون تغییر در `appsettings.Local.json`).
