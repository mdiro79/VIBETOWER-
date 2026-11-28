# VibeTower

**A floating desktop toolkit for Windows.** Capture a region, keep the result above other windows, and drag the file wherever you need it. The same launcher opens Work Pulse and your libraries for skills, prompts, and ideas.

[Download for Windows](https://github.com/mdiro79/VIBETOWER-/releases) · [English guide](docs/guide.en.md) · [راهنمای فارسی](docs/guide.fa.md)

![VibeTower radial menu design, with six tools arranged around a purple star](ui%20pics/Ethereal%20Castle%20Radial%20Menu.png)

| Tool | What it does |
| --- | --- |
| Screenshot | Select a region and keep a floating preview over it. Export PNG, JPEG, or WebP at five quality levels. |
| Record | Record one monitor region. Pause and resume. Export MP4, WebM, or MKV at five quality levels. System audio and microphone are optional. |
| Capture Shelf | Drop a capture under the launcher, hover over its card, and click to preview or play it. Drag the file out again when you need it. |
| Work Pulse | Add jobs with independent timers. An alarm appears when a timer expires. **I did it** restarts that job. |
| Manage Skill | Import a skill file, folder, or ZIP. Rename, find, categorize, color-code, and drag skills out as files. |
| Manage Prompt | Write and search prompts, attach reference files, and drag a text file and attachments out together. |
| Ideas | Save ideas with text and attachments, organize them by category, and open multiple pages. |
| Settings | Switch themes, choose the library folder, see RAM and disk use, set section storage limits, and clear export cache. |

## Install

1. Download the latest **VibeTower-Setup-…-win-x64.exe** from [GitHub Releases](https://github.com/mdiro79/VIBETOWER-/releases).
2. Run it on **64-bit Windows 11 or Windows 10 version 2004 or later**. Setup installs for the current account.
3. Leave **Download FFmpeg media engine** selected for recording and all export formats. Setup checks the publisher's download against a pinned SHA-256. If you're offline, run the media engine installer later from Settings.
4. Start VibeTower from the Start menu. Click the floating star to open its menu or drag the star to move it. Settings and Exit are also available from the tray icon.

## Build from source

Run this from the repository root with the .NET 8 SDK installed.

```powershell
dotnet publish src/VibeTower -c Release -r win-x64 --self-contained -p:DebugType=None -o artifacts/app
```

Install NSIS 3, then build the setup executable with these commands.

```powershell
$publish = (Resolve-Path artifacts/app).Path
$setup = Join-Path $PWD 'artifacts/VibeTower-Setup-0.1.0-win-x64.exe'
makensis "/DVERSION=0.1.0" "/DPUBLISH_FILES=$publish\*" "/DOUTPUT=$setup" installer/VibeTower.nsi
```

The Windows build and installer are x64. The published app is self-contained. The installer downloads FFmpeg from its Windows build publisher. Media capture and video playback use Windows desktop APIs. [FFmpeg build information and source links](https://www.gyan.dev/ffmpeg/builds/) · [NAudio](https://github.com/naudio/NAudio)

<div dir="rtl">

## معرفی فارسی

**وایب‌تاور** یک جعبه‌ابزار شناور برای ویندوز است. با کلیک روی ستاره، منوی دایره‌ای باز می‌شود. می‌توانی یک ناحیه را عکس یا ویدیو بگیری، فایل را به برنامه‌ای دیگر بکشانی، برای کارها تایمر بگذاری و اسکیل‌ها، پرامپت‌ها و ایده‌هایت را مدیریت کنی.

نسخهٔ نصبی برای ویندوز ۱۰ و ۱۱ نسخهٔ ۶۴ بیتی است. اطلاعات کتابخانه روی کامپیوتر ذخیره می‌شوند و محل پوشه از **Settings** قابل تغییر است. برای آشنایی با جزئیات و تصاویر هر بخش، راهنمای فارسی را ببین. [دانلود نسخهٔ نصبی](https://github.com/mdiro79/VIBETOWER-/releases) · [راهنمای تصویری فارسی](docs/guide.fa.md)

</div>
