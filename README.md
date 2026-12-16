# ClubOS — سامانه اختصاصی و مدرن مدیریت باشگاه بدنسازی

نرم‌افزار دسکتاپ ویندوز کاملاً مستقل (**Clean-Room**) مبتنی بر **.NET 8 + WPF Blazor Hybrid (`MudBlazor` RTL Dark-First)** برای مدیریت اعضا، شهریه، تردد، کمدهای هوشمند وای‌فای و مهاجرت امن از فایل‌های `.bak` قدیمی.

## وضعیت فاز ۱ (پایه و زیرساخت)
- ساختار ۷-پروژه‌ای کاملاً ماژولار (`Core`, `Application`, `Infrastructure`, `Hardware`, `Migration`, `Desktop`, `Tests`)
- پایگاه داده مدرن روی نمونه ایزوله `(local)\BORNA_TEST` (پورت مستقل `49733`، دیتابیس `ClubOS_Dev`) همراه با `DatabaseSafetyGuard` برای جلوگیری قطعی از اتصال تصادفی به نمونه زنده `SQLEXPRESS2022`
- درایور مقاوم کمد وای‌فای (`ResilientWifiLockerController`) با تایم‌اوت سخت‌گیرانه `1500ms`، بستن فوری سوکت (`Linger=0`)، صف اختصاصی به ازای هر IP با فاصله `60ms`، محافظت `Debounce 1500ms` و قفل ایمنی `Loopback-Only` در حالت توسعه
- رابط کاربری راست‌به‌چپ تاریک ورزشی (`Dark-First`) با پنل تنظیمات برندینگ پویا

## اجرای محلی (فقط روی محیط ایزوله)
```powershell
cd C:\Users\alpha\OpenBot\Shared\ClubOS
dotnet test
dotnet run --project src\ClubOS.Desktop\ClubOS.Desktop.csproj
```
