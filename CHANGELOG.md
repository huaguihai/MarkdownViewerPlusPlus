# Changelog

## [0.9.0] - 2026-05-21

### Inherited
- Forked from `nea/MarkdownViewerPlusPlus@1a3dddc` (last update 2018-04-29)

### Added
- WebView2-based rendering panel (Edge Chromium kernel)
- Mermaid 11.4.0 diagrams support (flowchart, sequence, gantt, etc.)
- KaTeX 0.16.11 math formulas support (inline `$…$` and block `$$…$$`)
- highlight.js 11.10.0 syntax highlighting
- `MarkdownViewerPlusPlus.Core` netstandard2.0 sub-project with cross-platform helpers
- xUnit test project with 14 unit tests covering Markdig pipeline, HTML template builder, and resource unpacker
- GitHub Actions CI (x86 + x64 Windows builds)
- WebView2 Runtime detection with friendly install prompt
- `WebView2Panel` async-initializing rendering control with JS bridge
- `WebResourceUnpacker` extracts embedded frontend assets to `%LOCALAPPDATA%`

### Changed
- .NET Framework target: 4.0 → 4.7.2
- Project format: legacy MSBuild → SDK-style with PackageReference
- Markdig: 0.15.0 → 0.37.0 (more correct GFM, automatic Mermaid diagram extension)
- HTML template extracted to `HtmlTemplateBuilder`
- Markdown pipeline factory extracted to `MarkdownPipelineFactory`
- PDF export: PDFsharp → WebView2.PrintToPdfAsync (Chromium fidelity)
- PDF options enums: PdfSharp.PageOrientation/PageSize → Core.Helper.PdfOrientation/PdfPageSize
- Plugin DLL: `MarkdownViewerPlusPlus.dll` → `MarkdownViewerPlusPlusNext.dll` (coexists with original)
- Menu title: "MarkdownViewer++" → "MarkdownViewer++ Next"
- User data folder: `MarkdownViewerPlusPlus` → `MarkdownViewerPlusPlusNext` (auto-isolated from original install)

### Removed
- `HtmlRenderer.Core` / `HtmlRenderer.WinForms` / `HtmlRenderer.PdfSharp` dependencies
- `PDFsharp` dependency
- `ILMerge` build step (multi-file distribution now)
- `Forms/MarkdownViewerHtmlPanel.cs`
- SVG image rendering shim (WebView2 handles SVG natively)

### Known Limitations
- Outlook "Send as Email" temporarily disabled (planned restore before 1.0)
- HTML export does not include rendered Mermaid/KaTeX output (1.0 will inline SVG)
- Requires Windows 10 1803+ / Windows 11 with WebView2 Runtime
