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


## ۳. مجوز دائمی دانلود از سرویس‌های گوگل

دانلود فایل‌ها و خروجی‌های تولیدشده (تصویر، ویدیو، صوت، فایل و سند) از دامنه‌های زیر **همیشه** با تایید قبلی کاربر مجاز است و نیازی به توقف یا پرسش مجدد برای تایید دانلود نیست:
- Google Drive (`drive.google.com`)
- Gemini (`gemini.google.com`)
- Google Flow (`flow.google.com`)
- Google AI Studio (`aistudio.google.com`)
