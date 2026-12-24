# پوشه افزونه‌های رابط کاربری (`plugins\`)

هر فایل `*.js` یا `*.css` که در این پوشه قرار دهید، هنگام اجرای `.\scripts\Build-AlphaWall.ps1` به‌صورت ایزوله (درون `try/catch`) وارد رابط کاربری می‌شود و می‌توانید بدون دست‌کاری کد هسته، امکانات جدید اضافه کنید.

## کنترل ترتیب و فعال/غیرفعال‌سازی (`plugins.json`)
- `disabled`: آرایه‌ای از نام فایل‌ها (بدون پسوند) که نباید در بیلد وارد شوند.
- `order`: ترتیب دقیق بارگذاری افزونه‌هایی که به ترتیب خاص نیاز دارند.
- `autoDiscover`: اگر `true` باشد، بقیه فایل‌های `.js` و `.css` به‌صورت خودکار به ترتیب الفبا اضافه می‌شوند.

## الگوی استاندارد نوشتن افزونه (فاز ۰ / API v2)
```javascript
'use strict';
ClubOS.registerPlugin({
  id: 'my-feature',
  name: 'افزونه نمونه',
  version: '1.0.0',
  roles: ['staff', 'manager'] // اختیاری
}, (api) => {
  // ذخیره‌سازی ایزوله مخصوص این افزونه
  const seen = api.store.get('seen', 0);

  // گوش دادن به رویدادهای هسته (Event Bus)
  api.on('op:visit.in', ({ payload }) => {
    api.store.set('seen', seen + 1);
  });

  // تزریق دکمه یا ویجت در یکی از Slotهای استاندارد
  api.registerSlot('desk.toolbar', 'my-btn', () =>
    api.helpers.btn('دکمه نمونه', 'my-act', { k: 'quiet sm', i: 'star' })
  );

  api.registerAction('my-act', () => api.toast('افزونه فعال است!'));
});
```

## Slotهای آماده برای تزریق UI
- `topbar.badges` — نوار بالا کنار وضعیت اتصال
- `desk.toolbar` — نوار ابزار بالای دیوار کمدها (کنار دکمه همگام‌سازی)
- `desk.after` — پایین بخش اصلی صفحه پذیرش
- `inspector.footer` — فوتر کارت بازرس کمد انتخاب‌شده
- `gate.meta` — زیر اطلاعات پاپ‌آپ ورود `#gate`
- `file.status` — پایین تب وضعیت در پرونده کشویی عضو

## رویدادهای آماده (Event Bus)
- `clubos:ready` — پایان بوت برنامه
- `route:change` — تغییر صفحه (`{ route, sub }`)
- `snapshot:updated` — به‌روزرسانی داده از هسته محلی (`{ live, rev }`)
- `op:before` / `op:after` / `op:<نام عملیات>` — مثل `op:visit.in`، `op:visit.out`، `op:visit.deny`، `op:locker.open`، `op:member.add`، `op:cash.close`
- `gate:show` / `gate:close` — نمایش یا بسته شدن پنجره ورود
- `file:open` / `file:close` — باز یا بسته شدن پرونده عضو
- `mode:change` / `skin:change` / `role:change` — تغییر تم، پوسته یا نقش کاربر
