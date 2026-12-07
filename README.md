# Papyrus

Combines images into one PDF kept under a target size, with a side-by-side preview to check the pages are still readable.
It uses the same stack as MacroPad, Soundboard and ImageToJpg: .NET 10, Avalonia 12.1.1, CommunityToolkit.Mvvm, ImageSharp, and a Core/App split.

## Structure

```
Papyrus.slnx
src/
├─ Papyrus.Core            no UI dependency
│  ├─ Imaging/   IImageLoader, ImageSharpLoader, CompositeImageLoader, SourceImage
│  ├─ Layout/    PageFormat, PageGeometry (page size + image placement in points)
│  ├─ Compression/
│  │   CompressionSettings, PageJob, EncodedPage, CompressionResult
│  │   JpegPageEncoder, PageWork (per-page ladder + cache), SizeBudgetCompressor
│  └─ Pdf/       PdfBuilder (PDFsharp 6), PdfRasterizer + PdfiumNative (PDF import)
└─ Papyrus.App             Avalonia, MVVM
   ├─ Services/   SettingsStore (settings.json)
   ├─ ViewModels/ MainWindowViewModel, PageItemViewModel, PageFormatOption
   └─ Views/      MainWindow (page list; "Comparer" tab: original vs compressed, synced zoom/scroll; "Document" tab: every page of the final PDF)
```

## How compression reaches the target

**The target size always wins.** The app never refuses to compress further for readability reasons. The user checks the result in the preview and raises the target if a page is too degraded. Pages under 100 DPI or under quality 30 get a ⚠ warning.

1. **Resolution ladder per page.** From the page format and margins, each image gets a physical size on paper. That gives a ladder of long-side sizes, from `MaxDpi` (300, never above the source) down to 64 px, in 15 % steps.
2. **Pass 1.** The budget (target minus estimated overhead) is split across pages by pixel area. Each page takes the highest resolution that fits its share at quality 30 (binary search over the ladder), then the highest quality at that resolution (binary search up to 90). Resolution is lowered before quality goes under 30. Only the smallest step goes lower, down to quality 5.
3. **Build and measure.** PDFsharp embeds the JPEGs unchanged, so the PDF is the sum of the JPEGs plus a few KB. The real overhead is measured after each pass.
4. **Adjust.** If the PDF is over the target, bytes are taken from the pages that can still shrink. If it is under 92 % of the target, the spare bytes go to the pages that can still improve. This takes at most 5 passes, and the result is the best one that fits.
5. **Unreachable target.** Only when every page is at 64 px and quality 5 and the PDF is still too big (absurdly small target) does the app report that it can't reach the target.

The "Dans le PDF" pane and the "Document" tab show the exact JPEG bytes that are in the PDF, laid out with the same page geometry, so the preview matches what the reader will see.

## Importing existing PDFs

PDFs can be added like images (picker, drag and drop, folders). Each page is rendered at 200 DPI on white with PDFium (`Pdf/PdfRasterizer`, direct P/Invoke to the `bblanchon.PDFium.Win32` binaries, no SkiaSharp dependency) and becomes its own page item, so it can be moved, rotated or removed on its own and goes through the same compression as photos. Text from imported PDFs becomes part of the image (no longer selectable). Password-protected PDFs are refused with a message.

## UI

- **Page list:** drag a page to reorder it (live, with auto-scroll at the edges), or use ▲/▼. ⟳ rotates, ✕ removes.
- **Comparer tab:** original vs compressed, synced scroll.
- **Document tab:** every page of the final PDF. Click a page to open it in the comparison.
- **Zoom:** slider, −/+ buttons, or Ctrl + mouse wheel (anchored on the cursor) in both tabs.
- **Settings persistence:** target size, unit, format, margins and black-and-white are saved to `settings.json` in `%AppData%\Papyrus` (`~/.config/Papyrus` on Linux) on every change and on close, then restored at startup.

## Build

```
dotnet build Papyrus.slnx
dotnet run --project src/Papyrus.App
```

## Installer

Requires Inno Setup 6 (`winget install JRSoftware.InnoSetup`).

```
.\installer\build-installer.ps1              # version from <Version> in Papyrus.App.csproj
.\installer\build-installer.ps1 -Version 1.1.0
```

It publishes a self-contained win-x64 build to `publish\win-x64`, then compiles `installer\Papyrus.iss` into `artifacts\installer\Papyrus-Setup-<version>.exe`. Installs per-machine or per-user (choice at start), French/English, optional desktop shortcut. Upgrades keep the same AppId: never change it.

## ImageSharp licence

`sixlabors.lic` goes in `src/Papyrus.Core/` (git-ignored). The Core assembly is still built as `PdfCompressor.Core` (see `<AssemblyName>` in `Papyrus.Core.csproj`) because the community key lists that name. With a key that lists `Papyrus.Core`, delete that line.

## Porting from ImageToJpg

- **HEIC/HEIF:** add `HeyRed.ImageSharp.Heif` and `LibHeif.Native` to Core. Wrap ImageToJpg's HEIC decode (content-based `ftyp` detection) in an `IImageLoader`. Register it first in `MainWindowViewModel._loader`:
  `new CompositeImageLoader(new HeifImageLoader(), new ImageSharpLoader())`.
- **Drag and drop:** `MainWindow.OnDrop` uses `e.DataTransfer.TryGetFiles()`. If ImageToJpg's handler differs on 12.1.1, use that one.
- **Palette / styles:** the colours in `App.axaml` come from ImageToJpg (#14151F / #5B7FF0). Swap in your shared template's resource dictionary if you have one.

## Next steps

- Drop files at a specific position in the list (currently appended at the end)
- Lazy rendering of imported PDF pages to reduce memory on very long documents (all pages are kept decoded, ~12 MB per A4 page)
- Option to render the saved PDF with PDFium (PDFtoImage) for a final check. Watch the SkiaSharp version against Avalonia's.
- Per-page crop / deskew for phone photos of documents
