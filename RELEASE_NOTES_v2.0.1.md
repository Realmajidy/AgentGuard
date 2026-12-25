# AgentGuard v2.0.1

Windows 10 / 11 (`x64`) · English & فارسی · MIT License (Open Source)

## Downloads

| File | Size | SHA-256 |
| --- | ---: | --- |
| `AgentGuard-2.0.1-x64.zip` | 43.15 MB | `75D14B5E3FB942F42BB96F8F0D2ED47BC9A6F90EDE9858E492C8ACE87FEBF0E4` |
| `Install.ps1` + `Setup.cmd` | < 4 KB | Included in `SHA256SUMS.txt` |
| `SHA256SUMS.txt` | < 1 KB | Included in assets |

Requires a local **.NET 10 x64 runtime**. Extract and run `Launch.cmd`, or keep `AgentGuard-2.0.1-x64.zip`, `Install.ps1`, and `Setup.cmd` together and run `Setup.cmd`.

## What's New & Hardened

- **Safe JSON hook merging:** Merges AgentGuard entries into existing Codex and Antigravity hook files while preserving unrelated entries, and manages both project and user-level hooks from Token Guardian.
- **No implicit permission override:** Codex `PreToolUse` only rewrites single literal `.log` read commands without returning an explicit `allow` decision; empty `filter-log` input returns non-zero so failed reads are not reported as success.
- **Any local fixed drive:** Replaced single-drive restrictions with canonical local fixed-drive validation, drive-relative launcher/runtime discovery, and `AGENTGUARD_COMPONENT`, `AGENTGUARD_DOTNET_ROOT`, and `AGENTGUARD_DOTNET` overrides.
- **Resilient daemon & reloads:** Isolated background workers, guarded storage polling and lifecycle updates, preserved session counters/alerts/disk history across settings reloads, and handled busy maintenance leases cleanly.
- **Forward-compatible JSON & shared profiles:** Unknown fields are ignored in settings and efficiency ledgers (with disk flush + `.bak` recovery); hooks, CLI, and Playground share one `Optimizer.FromSettings` profile mapping.
- **Context scan & UI fixes:** Honors `.agentguard.json`, narrows sensitive-file false positives (no longer flagging ordinary names like `tokenizer.cs` or `author.cs`), reads the assembly version in About, skips zero-saving Playground copies, and guards tray/polling/close paths.
- **Open-source release:** Clean `nuget.config` pointing to `nuget.org`, MIT License, GitHub Actions CI, issue/PR templates, `SECURITY.md`, `CONTRIBUTING.md`, and `THIRD_PARTY_NOTICES.md`.
- **Elevated IPC fix:** Matched the named pipe security descriptor owner to the process token's default owner (`identity.Owner ?? user`) while keeping the DACL strictly scoped to `identity.User` and denying network identities, fixing `PipeOptions.CurrentUserOnly` under elevated Windows sessions (including GitHub Actions `windows-latest`).

Verified with `build.ps1 -Offline -Configuration Release -Publish`: **98 / 98 tests passed** (`Core`: 21, `Infrastructure`: 6, `Integration`: 9, `Safety`: 62), 0 warnings, 0 errors.

---

## تغییرات نسخه 2.0.1

- **ادغام امن فایل‌های Hook:** ورودی‌های AgentGuard بدون حذف تنظیمات قبلی کاربر در فایل‌های Codex و Antigravity ادغام می‌شوند و مدیریت هوک‌های پروژه‌ای و کاربری از صفحه Token Guardian انجام می‌شود.
- **بدون تغییر مجوزهای امنیتی:** هوک `PreToolUse` در Codex فقط متن دستور خواندن ساده `.log` را بازنویسی می‌کند و `allow` صریح برنمی‌گرداند؛ ورودی خالی `filter-log` کد خروج غیرصفر برمی‌گرداند تا خطای خواندن پنهان نشود.
- **پشتیبانی از تمام درایوهای محلی:** محدودیت تک‌درایو حذف شد و اسکریپت‌های بیلد و اجرا مسیر را به‌صورت نسبی یا از متغیرهای `AGENTGUARD_COMPONENT`، `AGENTGUARD_DOTNET_ROOT` و `AGENTGUARD_DOTNET` می‌خوانند.
- **پایداری Daemon و Reload:** ایزوله‌سازی workerهای پس‌زمینه، محافظت از استعلام حافظه و چرخه حیات، حفظ شمارنده‌های نشست/هشدارها/تاریخچه دیسک هنگام تغییر تنظیمات و مدیریت صحیح قفل نگهداری.
- **سازگاری روبه‌جلو و پروفایل یکپارچه:** نادیده گرفتن فیلدهای ناشناخته در `settings.json` و `efficiency.json` (با ذخیره امن و `.bak`) و اشتراک‌گذاری `Optimizer.FromSettings` بین Hook، CLI و Playground.
- **اصلاحات اسکن پروژه و UI:** پشتیبانی از `.agentguard.json`، کاهش خطای کاذب تشخیص فایل‌های حساس (`tokenizer.cs` و `author.cs`)، نمایش نسخه واقعی در About، عدم ثبت کپی‌های بدون صرفه‌جویی و محافظت از مسیرهای tray/polling/close.
- **آماده‌سازی متن‌باز:** `nuget.config` استاندارد برای `nuget.org`، مجوز MIT، پایپ‌لاین GitHub Actions CI، قالب‌های Issue و PR و مستندات کامل `SECURITY.md`، `CONTRIBUTING.md` و `THIRD_PARTY_NOTICES.md`.

تأییدشده با `build.ps1 -Offline -Configuration Release -Publish`: **۹۸ از ۹۸ تست پاس شدند**، بدون warning و بدون error.

---

Build is unsigned — verify `SHA-256` from `SHA256SUMS.txt` before running. Third-party notices: `THIRD_PARTY_NOTICES.md`.
