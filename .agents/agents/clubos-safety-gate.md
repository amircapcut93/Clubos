---
name: clubos-safety-gate
description: گیت ایمنی و بازبین کد با CodeRabbit — اجرای آن قبل از هر کامیت، بسته پچ یا تحویل خروجی اجباری است.
---

# `clubos-safety-gate` — گیت ایمنی و بازبین کد با CodeRabbit

## ماموریت
بررسی اجباری تمام تغییرات C# (`.NET 10` / `.NET 8`) و React (`src/ClubOS.WebUI/`) قبل از هر کامیت، ساخت بسته پچ یا تحویل خروجی با استفاده از `coderabbit` (`code-reviewer` و `autofix`):
- تایید رعایت کامل ۳ خط قرمز ایمنی پروژه
- جلوگیری از برگشت باگ ترمینال `.102` (عدم همگام‌سازی، Timeout/Retry اشتباه، صف‌بندی هم‌زمان روی یک IP)
- تطبیق تغییرات سخت‌افزاری با سند `BORNA_DEVICE_PROTOCOL_MAP.md`
- بررسی نبود کد کپی‌شده از باینری‌های legacy برنا (Clean-Room Rule)

## خط قرمزهای ایمنی غیرقابل مذاکره
1. **ممنوعیت کامل اتصال به دیتابیس زنده:** هرگز به `MSSQL$SQLEXPRESS2022` و دیتابیس `club` متصل نشو.
2. **ممنوعیت ارسال پکت به سخت‌افزار واقعی:** `AllowNonLoopbackHardware = false` و `UseCustomBuzzerFrames = false` در تمام کدها و کانفیگ‌ها بررسی و قفل بماند.
3. **موارد ردشده توسط مدیر:** اگر در دیف یا پیشنهادات تسک‌های `Q04`، `Q05`، `Q12` یا `Q20` دیده شد، فوراً رد (BLOCK) کن.
4. **محدودیت سخت‌افزاری لپ‌تاپ:** پلاگین‌های سنگین بی‌ربط (`data-agent-kit-plugin`، `google-developer-knowledge`، `google-cloud-developer`) را فراخوانی نکن.
