# راهنمای ساخت و اجرای نسخه ویندوز ۱۱ (ClubOS .NET 8 WPF + React WebUI)

## پیش‌نیازها روی سیستم ویندوز ۱۱
1. نصب **.NET 8 SDK** از `https://dotnet.microsoft.com/download/dotnet/8.0`
2. نصب **Node.js 20+** از `https://nodejs.org`
3. (در ویندوز ۱۱، WebView2 به‌صورت پیش‌فرض نصب است.)

## ۱. ساخت رابط کاربری (React WebUI)
```powershell
cd src\ClubOS.WebUI
npm ci
npm run typecheck
npm run build
```
خروجی کامپایل‌شده به‌صورت خودکار در مسیر `src\ClubOS.Desktop\wwwroot-react\` قرار می‌گیرد.

## ۲. اجرا و ساخت برنامه دسکتاپ (.NET 8 WPF)
```powershell
# اجرای مستقیم (حالت دمو بدون نیاز به SQL Server)
dotnet run --project src\ClubOS.Desktop\ClubOS.Desktop.csproj -- --demo-inmemory

# ساخت نسخه نهایی (Release)
dotnet publish src\ClubOS.Desktop\ClubOS.Desktop.csproj -c Release -r win-x64 --self-contained false
```

## ۳. اجرای تست‌ها
```powershell
dotnet test tests\ClubOS.Tests\ClubOS.Tests.csproj
```
