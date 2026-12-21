---
trigger: always_on
description: قوانین دائمی مسیریابی ساب‌ایجنت‌ها و خط قرمزهای ایمنی پروژه ClubOS (ALPHA FITNESS GYM).
---

# قوانین دائمی مسیریابی و ایمنی ClubOS (Routing & Safety Rules)

این قوانین در تمام سشن‌های پروژه **ClubOS (باشگاه ALPHA FITNESS GYM)** به‌صورت خودکار و بدون نیاز به یادآوری کاربر اعمال می‌شوند.

## ۱. مسیریابی خودکار ساب‌ایجنت‌ها (Auto-Routing)

| شرایط فراخوانی | ساب‌ایجنت الزامی | توضیح |
|---|---|---|
| قبل از هر تغییر در لایه سخت‌افزار یا دیتابیس | **`borna-protocol-analyst`** | تحلیل استاتیک و فقط-خواندنی پروتکل برنا، ترمینال `.102`، فریم‌ها و اسکیمای دیتابیس |
| هر کار فرانت‌اند (`src/ClubOS.WebUI/`، `ui-prototypes`) و تست عملکردی مرورگر | **`clubos-ui-engineer`** | تست فقط روی سرور مجازی v4 + پایش Memory Leak و LCP در Chrome DevTools |
| قبل از هر کامیت، بسته پچ یا تحویل خروجی | **`clubos-safety-gate`** | اجرای **اجباری** CodeRabbit برای بررسی ایمنی، جلوگیری از باگ `.102` و تطبیق با سند پروتکل |
| پس از تایید هر فاز یا کشف نکته فنی جدید | **`clubos-architect-sync`** | آپدیت معماری (`egm`)، ثبت دانش در Obsidian محلی و همگام‌سازی Google Drive (`amircapcut93@gmail.com`) |

## ۲. خط قرمزهای ایمنی غیرقابل مذاکره

1. **ممنوعیت کامل اتصال به دیتابیس زنده:** هرگز به سرویس زنده `MSSQL$SQLEXPRESS2022` و دیتابیس `club` متصل نشو. فقط `BORNA_TEST`، `ClubOS_Dev` یا `virtual_clubos.db` و سرور مجازی `clubos_virtual_server.py` (نسخه v4) مجاز هستند.
2. **ممنوعیت ارسال پکت به سخت‌افزار واقعی:** در تمام کدها، تست‌ها و بررسی‌ها باید `AllowNonLoopbackHardware = false` و `UseCustomBuzzerFrames = false` باقی بماند و هیچ پکت یا پینگ فعالی به IPهای واقعی باشگاه (`192.168.1.101-102` و `.201-.206`) ارسال نشود.
3. **موارد ردشده توسط مدیر:** تسک‌های `Q04`، `Q05`، `Q12` و `Q20` به هیچ وجه پیاده‌سازی یا پیشنهاد نشوند.
4. **محدودیت سخت‌افزاری لپ‌تاپ:** لپ‌تاپ میزبان ۱۵.۷ گیگابایت رم دارد و هم‌زمان برنا و SQL Server روی آن اجرا هستند؛ بنابراین پلاگین‌های سنگین بی‌ربط (به‌خصوص `data-agent-kit-plugin`، `google-developer-knowledge` و `google-cloud-developer`) را در این پروژه فراخوانی نکن.
5. **همگام‌سازی دائمی `publish\ClubOS-App`:** پس از هر بیلد موفق فرانت‌اند (`npm run build` در `src/ClubOS.WebUI/`)، خروجی `src\ClubOS.Desktop\wwwroot-react` باید **همیشه** به‌صورت خودکار با `publish\ClubOS-App\wwwroot-react` همگام‌سازی (mirror) شود (بدون تغییر در `appsettings.Local.json` یا قفل‌های ایمنی).

## ۳. مجوز دائمی دانلود از سرویس‌های گوگل

دانلود فایل‌ها و خروجی‌های تولیدشده (تصویر، ویدیو، صوت، فایل و سند) از دامنه‌های زیر **همیشه** با تایید قبلی کاربر مجاز است و نیازی به توقف یا پرسش مجدد برای تایید دانلود نیست:
- Google Drive (`drive.google.com`)
- Gemini (`gemini.google.com`)
- Google Flow (`flow.google.com`)
- Google AI Studio (`aistudio.google.com`)
