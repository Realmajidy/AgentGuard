<div align="center">

<img src="assets/hero.png" alt="AgentGuard" width="100%" />

<br />

<p>
  <a href="README.md"><strong>English</strong></a> &nbsp;·&nbsp; <strong>فارسی</strong>
</p>

<p dir="rtl">
  مانیتور محلی ایجنت‌های هوش مصنوعی، پایش سلامت درایوها و فیلتر خودکار لاگ ترمینال برای Codex و Antigravity در ویندوز.
</p>

<p dir="rtl">
  <a href="https://github.com/Realmajidy/AgentGuard/releases/latest"><strong>دانلود v2.0.1</strong></a> &nbsp;·&nbsp;
  <a href="CHANGELOG.md">تغییرات</a> &nbsp;·&nbsp;
  <a href="docs/PRODUCT.md">مستندات</a> &nbsp;·&nbsp;
  <a href="SECURITY.md">امنیت</a> &nbsp;·&nbsp;
  <a href="CONTRIBUTING.md">مشارکت</a> &nbsp;·&nbsp;
  <a href="https://github.com/Realmajidy/AgentGuard/issues">گزارش مشکل</a>
</p>

<p>
  <a href="https://github.com/Realmajidy/AgentGuard/actions/workflows/ci.yml"><img src="https://github.com/Realmajidy/AgentGuard/actions/workflows/ci.yml/badge.svg" alt="CI" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-D4D4D4?style=flat-square&labelColor=141414" alt="MIT License" /></a>
  <img src="https://img.shields.io/badge/Platform-Windows%2011%20x64-FFFFFF?style=flat-square&labelColor=141414" alt="Windows 11 x64" />
  <img src="https://img.shields.io/badge/.NET-10.0-D4D4D4?style=flat-square&labelColor=141414" alt=".NET 10.0" />
</p>

</div>

---

<div dir="rtl" align="right">

<h2>دانلود — نسخه 2.0.1</h2>

<p>نسخه unpackaged برای <strong>ویندوز 10 و 11 (۶۴ بیتی)</strong> با همراه داشتن Windows App SDK runtime (نیازمند نصب محلی <strong>.NET 10 x64 runtime</strong>).</p>

<table width="100%">
  <thead>
    <tr>
      <th align="left">فایل</th>
      <th align="center">حجم</th>
      <th align="right">توضیح</th>
      <th align="center">لینک</th>
    </tr>
  </thead>
  <tbody>
    <tr>
      <td align="left" dir="ltr"><code>AgentGuard-2.0.1-x64.zip</code></td>
      <td align="center" dir="ltr">43.15 MB</td>
      <td align="right">داشبورد WinUI 3، سرویس پس‌زمینه (Daemon)، ابزار CLI و لانچرها</td>
      <td align="center"><a href="https://github.com/Realmajidy/AgentGuard/releases/download/v2.0.1/AgentGuard-2.0.1-x64.zip">دانلود</a></td>
    </tr>
    <tr>
      <td align="left" dir="ltr"><code>Install.ps1</code> + <code>Setup.cmd</code></td>
      <td align="center" dir="ltr">&lt; 4 KB</td>
      <td align="right">نصب‌کننده آفلاین با بررسی SHA-256 و استخراج مجزا</td>
      <td align="center"><a href="https://github.com/Realmajidy/AgentGuard/releases/tag/v2.0.1">صفحه Release</a></td>
    </tr>
    <tr>
      <td align="left" dir="ltr"><code>SHA256SUMS.txt</code></td>
      <td align="center" dir="ltr">&lt; 1 KB</td>
      <td align="right">هش فایل‌ها برای بررسی اصالت</td>
      <td align="center"><a href="https://github.com/Realmajidy/AgentGuard/releases/download/v2.0.1/SHA256SUMS.txt">مشاهده</a></td>
    </tr>
  </tbody>
</table>

<p>تمام نسخه‌ها در <a href="https://github.com/Realmajidy/AgentGuard/releases">صفحه Releases</a> قرار دارند. بدون ثبت Windows Service، بدون دستکاری رجیستری، بدون اجرای خودکار در استارتاپ و بدون نیاز به دسترسی Administrator.</p>

<hr />

<h2>امکانات اصلی</h2>

<ul>
  <li><strong>فیلتر خودکار لاگ ترمینال (Token Guardian):</strong> فشرده‌سازی محلی لاگ‌های تکراری بیلد و تست برای <strong>Codex</strong> (فیلتر <code>PreToolUse</code> برای خواندن ساده فایل‌های <code>.log</code> به‌همراه <code>PostToolUse</code>) و <strong>Antigravity</strong> (<code>run_command</code>، <code>command_status</code> و خواندن شماره‌دار <code>read_file</code> روی <code>.log</code>) با حفظ خطاها، هشدارها، شماره خطوط و انتهای لاگ.</li>
  <li><strong>ادغام امن Hookها:</strong> افزودن ورودی‌های AgentGuard به فایل‌های هوک پروژه‌ای (<code>.codex/hooks.json</code> و <code>.agents/hooks.json</code>) یا کاربری (<code>~/.codex/hooks.json</code> و <code>~/.gemini/config/hooks.json</code>) بدون حذف تنظیمات قبلی کاربر. هرگز مجوز <code>allow</code> صریح برنمی‌گرداند و کنترل دسترسی نزد کلاینت باقی می‌ماند.</li>
  <li><strong>Playground و تحلیل مصرف توکن:</strong> مقایسه خروجی اصلی و بهینه‌شده در ۴ پروفایل (<code>Conservative</code>، <code>Balanced</code>، <code>Aggressive</code>، <code>Custom</code>)، آمار بایت‌های واقعی، تخمین صرفه‌جویی توکن (<code>4 UTF-8 bytes/token</code>)، نمودار ۳۰ روزه و محاسبه اختیاری هزینه.</li>
  <li><strong>پایش زنده ایجنت‌ها و پروسس‌ها:</strong> Daemon مستقل (<code>AgentGuard.Daemon.exe</code>) برای شناسایی Codex و Antigravity، مصرف CPU/RAM، نرخ خواندن/نوشتن I/O، هشدار نوشتن مداوم و حجم فایل‌های WAL/SHM از طریق named pipe اختصاصی کاربر و سشن (<code>AgentGuard.v6</code>).</li>
  <li><strong>سلامت فقط-خواندنی درایوها:</strong> دریافت اطلاعات دیسک از ویندوز (<code>MSFT_PhysicalDisk</code> و <code>MSFT_StorageReliabilityCounter</code>)، خواندن مستقیم لاگ سلامت NVMe SMART (<code>log page 02h</code>)، ویژگی‌های ATA SMART (هاردهای WD) و تغییرات فعالیت خواندن/نوشتن دیسک‌های فیزیکی.</li>
  <li><strong>بررسی متادیتای پروژه‌ها:</strong> اسکن پروژه‌ها بر اساس فایل اختیاری <code>.agentguard.json</code>، شناسایی فایل‌های تولیدشده، lockfileها، لاگ‌ها و فایل‌های تکراری (با SHA-256 اختیاری) بدون تغییر هیچ فایلی.</li>
  <li><strong>نگهداری کنترل‌شده و قابل بازیابی:</strong> دستورات صریح CLI (نیازمند <code>--apply</code> و بیکار بودن ایجنت‌ها) برای checkpoint/VACUUM دیتابیس SQLite با بک‌آپ تاییدشده، قرنطینه و بازیابی لاگ، مدیریت امن بلاک قوانین، جابه‌جایی NTFS junction با rollback و قالب‌بندی محدود <code>/handoff</code>.</li>
  <li><strong>کاملاً محلی و خصوصی:</strong> اجرای ۱۰۰٪ آفلاین؛ بدون تله‌متری، بدون ارسال داده به سرور یا سرویس ابری. از تمام درایوهای محلی استاندارد پشتیبانی می‌شود.</li>
</ul>

<hr />

<h2>شروع سریع</h2>

<ol>
  <li><strong>.NET 10 x64 runtime</strong> را نصب کنید (یا پوشه پرتابل <code>Component\dotnet</code> را کنار ریشه درایو قرار دهید).</li>
  <li>فایل <code>AgentGuard-2.0.1-x64.zip</code> را دانلود و استخراج کنید (یا همراه <code>Install.ps1</code> و <code>Setup.cmd</code> قرار داده و <code>Setup.cmd</code> را اجرا کنید).</li>
  <li><code>Launch.cmd</code> را اجرا کنید؛ داشبورد به‌صورت خودکار به Daemon متصل شده یا آن را راه‌اندازی می‌کند.</li>
  <li>از صفحه <strong>Token Guardian</strong> هوک‌های پروژه‌ای یا کاربری را فعال کنید یا لاگ‌ها را در <strong>Playground</strong> تست نمایید.</li>
</ol>

<hr />

<h2>استفاده از CLI</h2>

</div>

```powershell
# فیلتر کردن خروجی ترمینال از stdin
Get-Content .\build.log | .\ag.cmd sanitize --summary

# اجرای امن یک ابزار نیتیو (جداسازی stdout/stderr و حفظ exit code)
.\ag.cmd run --lines 80 --tail 15 -- git --no-optional-locks status --short

# مدیریت هوک‌ها در یک پروژه
.\ag.cmd hooks status "C:\Projects\Example"
.\ag.cmd hooks enable "C:\Projects\Example"

# بررسی توصیه‌های کانتکست و گزارش صرفه‌جویی محلی
.\ag.cmd recommend . "src/Program.cs" "dist/app.min.js"
.\ag.cmd /efficiency-report
```

<div dir="rtl" align="right">

<hr />

<h2>ساخت از سورس‌کد</h2>

<p>نیازمند <strong>ویندوز 10/11 (۶۴ بیتی)</strong> و <strong>.NET 10 SDK</strong> نسخه مشخص‌شده در <code>global.json</code> (<code>10.0.405</code>).</p>

</div>

```powershell
# بیلد Release، اجرای هر ۹۸ تست و ساخت خروجی publish
.\build.ps1 -Configuration Release -Publish

# یا مستقیماً با dotnet CLI
dotnet restore AgentGuard.sln -p:Platform=x64
dotnet build AgentGuard.sln -c Release --no-restore -p:Platform=x64
dotnet test AgentGuard.sln -c Release --no-build -p:Platform=x64
```

<div dir="rtl" align="right">

<hr />

<h2>بررسی اصالت فایل (SHA-256)</h2>

</div>

```powershell
Get-FileHash -Algorithm SHA256 .\AgentGuard-2.0.1-x64.zip
```

<div dir="rtl" align="right">

<table width="100%">
  <thead>
    <tr>
      <th align="left">فایل</th>
      <th align="left">SHA-256</th>
    </tr>
  </thead>
  <tbody>
    <tr><td align="left" dir="ltr"><code>AgentGuard-2.0.1-x64.zip</code></td><td align="left" dir="ltr"><code>616B91E6D76328D24AEEFC024EC4263D48C6565CCA89C3A836CC475AB2405E72</code></td></tr>
    <tr><td align="left" dir="ltr"><code>src/AgentGuard.UI/AgentGuard.UI.exe</code></td><td align="left" dir="ltr"><code>FF98B5A5265A761CA774849047105B6F9B2B64553DAA1A29DE31E8AF27327AC5</code></td></tr>
    <tr><td align="left" dir="ltr"><code>src/AgentGuard.Daemon/AgentGuard.Daemon.exe</code></td><td align="left" dir="ltr"><code>0BF3EE6E14D0448F8D6AA29EFBC2396FD3EDB2599B0BF9850C73B9619386FC0C</code></td></tr>
    <tr><td align="left" dir="ltr"><code>src/AgentGuard.Daemon/AgentGuard.Core.dll</code></td><td align="left" dir="ltr"><code>201F6CA81BBEE063E267DF5DD71033879F48A408938F50FDA1DB50EB0E307B09</code></td></tr>
    <tr><td align="left" dir="ltr"><code>src/AgentGuard.Daemon/AgentGuard.Infrastructure.dll</code></td><td align="left" dir="ltr"><code>99B460B93F396DD59FB03C78EB1F86BC3AC833B9E6D304C2E90FA2CC1C6E47A8</code></td></tr>
    <tr><td align="left" dir="ltr"><code>src/AgentGuard.Daemon/AgentGuard.Integrations.dll</code></td><td align="left" dir="ltr"><code>2DF2F4981CBED04C9D6D0AC98684C0C671BF006C4AB87DB77950CFC0B788838D</code></td></tr>
  </tbody>
</table>

<hr />

<h2>نکات</h2>

<ul>
  <li><strong>متن‌باز:</strong> تحت مجوز <a href="LICENSE">MIT License</a> منتشر شده است. فهرست کتابخانه‌های شخص ثالث در <a href="THIRD_PARTY_NOTICES.md">THIRD_PARTY_NOTICES.md</a> قرار دارد.</li>
  <li><strong>بدون امضای دیجیتال:</strong> ممکن است SmartScreen ویندوز در اولین اجرا هشدار دهد؛ پیش از اجرا هش <code>SHA-256</code> را چک کنید یا مستقیم از سورس بسازید.</li>
  <li><strong>میان‌برها:</strong> <code>Ctrl+K</code> جستجوی محلی را باز می‌کند و <code>Escape</code> به داشبورد برمی‌گردد. بستن پنجره آن را در tray مخفی می‌کند در حالی که Daemon مستقل ادامه می‌دهد.</li>
  <li><strong>استقلال:</strong> AgentGuard وابستگی یا تایید رسمی از OpenAI، Google یا Microsoft ندارد.</li>
</ul>

</div>
