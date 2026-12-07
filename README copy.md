# PdfCompressor

Combines images into one PDF kept under a target size, with a side-by-side preview to check the pages are still readable.
It uses the same stack as MacroPad, Soundboard and ImageToJpg: .NET 10, Avalonia 12.1.1, CommunityToolkit.Mvvm, ImageSharp, and a Core/App split.

## Structure

```
PdfCompressor.slnx
src/
├─ PdfCompressor.Core            no UI dependency
│  ├─ Imaging/   IImageLoader, ImageSharpLoader, CompositeImageLoader, SourceImage
│  ├─ Layout/    PageFormat, PageGeometry (page size + image placement in points)
│  ├─ Compression/
│  │   CompressionSettings, PageJob, EncodedPage, CompressionResult
│  │   JpegPageEncoder, PageWork (per-page ladder + cache), SizeBudgetCompressor
│  └─ Pdf/       PdfBuilder (PDFsharp 6)
└─ PdfCompressor.App             Avalonia, MVVM
   ├─ ViewModels/ MainWindowViewModel, PageItemViewModel, PageFormatOption
   └─ Views/      MainWindow (page list, original vs compressed preview, synced zoom/scroll)
```

## How compression reaches the target

1. **Readability range per page.** From the page format and margins, each image gets a physical size on paper. That gives a resolution ladder, from `MaxDpi` (300) down to `MinDpi` (150 by default) in 15 % steps. The ladder never goes above the source resolution.
2. **Pass 1.** The budget (target minus estimated overhead) is split across pages by pixel area. Each page takes the highest resolution, then the highest JPEG quality (binary search between 35 and 90), that fits its share.
3. **Build and measure.** PDFsharp embeds the JPEGs unchanged, so the PDF is the sum of the JPEGs plus a few KB. The real overhead is measured after each pass.
4. **Adjust.** If the PDF is over the target, bytes are taken from the pages that can still shrink. If it is under 92 % of the target, the spare bytes go to the pages that can still improve. This takes at most 5 passes, and the result is the best one that fits.
5. **Impossible target.** If every page is at minimum quality and minimum DPI and the PDF is still too big, the app says so. It does not go below the readability limit.

The "Dans le PDF" pane shows the exact JPEG bytes that are in the PDF, so the preview matches what the reader will see.

## Build

```
dotnet build PdfCompressor.slnx
dotnet run --project src/PdfCompressor.App
```

## Porting from ImageToJpg

- **HEIC/HEIF:** add `HeyRed.ImageSharp.Heif` and `LibHeif.Native` to Core. Wrap ImageToJpg's HEIC decode (content-based `ftyp` detection) in an `IImageLoader`. Register it first in `MainWindowViewModel._loader`:
  `new CompositeImageLoader(new HeifImageLoader(), new ImageSharpLoader())`.
- **Drag and drop:** `MainWindow.OnDrop` uses `e.DataTransfer.TryGetFiles()`. If ImageToJpg's handler differs on 12.1.1, use that one.
- **Palette / styles:** the colours in `App.axaml` come from ImageToJpg (#14151F / #5B7FF0). Swap in your shared template's resource dictionary if you have one.

## Next steps

- Reorder pages by drag and drop in the list (currently ▲/▼ buttons)
- Option to render the saved PDF with PDFium (PDFtoImage) for a final check. Watch the SkiaSharp version against Avalonia's.
- Per-page crop / deskew for phone photos of documents
- Installer (Inno Setup, as for MacroPad)
