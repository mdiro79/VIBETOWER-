# VibeTower

**A floating desktop toolkit for Windows.** Capture a region, keep the result above other windows, and drag the file wherever you need it. The same launcher opens Work Pulse and your libraries for skills, prompts, and ideas.

[Download for Windows](https://github.com/mdiro79/VIBETOWER-/releases) · [English guide](docs/guide.en.md) · [راهنمای فارسی](docs/guide.fa.md)

![VibeTower on Windows, with six desktop tools around the purple star](docs/images/menu.png)

| Tool | What it does |
| --- | --- |
| Screenshot | Select a region and keep a floating preview over it. Export PNG, JPEG, or WebP at five quality levels. |
| Record | Record one monitor region. Pause and resume. Export MP4, WebM, or MKV at five quality levels. System audio and microphone are optional. |
| Capture Shelf | Drag a capture to reveal the drop target below the launcher. Drop it there, then click its thumbnail to preview it or drag it out as a file. |
| Work Pulse | Add jobs with independent timers. An alarm appears when a timer expires. **I did it** restarts that job. |
| Manage Skill | Import a skill file, folder, or ZIP. Rename, find, categorize, color-code, and drag skills out as files. |
| Manage Prompt | Write and search prompts, attach reference files, and drag a text file and attachments out together. |
| Ideas | Save ideas with text and attachments, organize them by category, and open multiple pages. |
| Settings | Switch themes, reduce motion, choose the library folder, see RAM and disk use, set section storage limits, and clear export cache. |

## Install

1. Download the latest **VibeTower-Setup-…-win-x64.exe** from [GitHub Releases](https://github.com/mdiro79/VIBETOWER-/releases).
2. Run it on **64-bit Windows 11 or Windows 10 version 2004 or later**. Setup installs for the current account and is unsigned.
3. The installer includes the .NET runtime and media engine. Setup and its recording tools work offline.
4. Leave **Create a desktop shortcut** checked if you want a desktop icon. Start VibeTower from the shortcut or the Start menu. Click the floating star to open its menu or drag the star to move it. Settings and Exit are also available from the tray icon.

## Build from source

On Ubuntu with the .NET 8 SDK, NSIS, NASM, and the x64 MinGW-w64 POSIX C and C++ toolchain, run these commands from the repository root.

```bash
dotnet publish src/VibeTower -c Release -r win-x64 --self-contained -p:DebugType=None -o artifacts/app
installer/media/build.sh artifacts/app artifacts/VibeTower-FFmpeg-source.tar.gz
version=$(sed -n 's/.*<Version>\([^<]*\)<\/Version>.*/\1/p' src/VibeTower/VibeTower.csproj)
makensis "-DVERSION=$version" "-DPUBLISH_FILES=$PWD/artifacts/app/*" "-DOUTPUT=$PWD/artifacts/VibeTower-Setup-$version-win-x64.exe" installer/VibeTower.nsi
```

The build verifies the upstream source archives. GitHub Releases includes the exact sources and build recipe for the bundled FFmpeg executable, plus SHA-256 checksums. [Media engine notice](installer/media/NOTICE.txt) · [NAudio](https://github.com/naudio/NAudio)

<div dir="rtl">

## معرفی فارسی

**وایب‌تاور** یک جعبه‌ابزار شناور برای ویندوز است. با کلیک روی ستاره، منوی دایره‌ای باز می‌شود. می‌توانی یک ناحیه را عکس یا ویدیو بگیری، فایل را به برنامه‌ای دیگر بکشانی، برای کارها تایمر بگذاری و اسکیل‌ها، پرامپت‌ها و ایده‌هایت را مدیریت کنی.

نسخهٔ نصبی برای ویندوز ۱۰ و ۱۱ نسخهٔ ۶۴ بیتی است. بستهٔ نصب شامل موتور ضبط و پیش‌نیازهاست و آفلاین نصب می‌شود. اطلاعات کتابخانه روی کامپیوتر ذخیره می‌شوند و محل پوشه از **Settings** قابل تغییر است. برای آشنایی با جزئیات و تصاویر هر بخش، راهنمای فارسی را ببین. [دانلود نسخهٔ نصبی](https://github.com/mdiro79/VIBETOWER-/releases) · [راهنمای تصویری فارسی](docs/guide.fa.md)

</div>
