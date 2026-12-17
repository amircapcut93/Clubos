# راهنمای ساخت نصاب ویندوز ۱۱ (ClubOS Tauri v2 + Rust)

## پیش‌نیازها روی لپ‌تاپ ویندوز ۱۱
1. نصب **Rust** از `https://rustup.rs` (با پیش‌فرض MSVC Build Tools)
2. نصب **Node.js 18+** از `https://nodejs.org`
3. (در ویندوز ۱۱، WebView2 به‌صورت پیش‌فرض نصب است.)

## اجرای نسخه توسعه (Dev)
```powershell
npm install
npm run tauri dev
```

## ساخت فایل نصاب نهایی ویندوز (.msi و .exe)
```powershell
npm run tauri build
```
خروجی نهایی در مسیر `src-tauri\target\release\bundle\msi\` و `nsis\` آماده نصب روی لپ‌تاپ پذیرش است.
