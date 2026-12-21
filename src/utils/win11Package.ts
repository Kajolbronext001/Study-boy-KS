import JSZip from 'jszip';

export interface Win11SourceFile {
  path: string;
  language: string;
  description: string;
  content: string;
}

export const WIN11_PACKAGE_FILES: Win11SourceFile[] = [
  {
    path: 'StudyZone.csproj',
    language: 'xml',
    description: 'Windows 10/11+ x64 self-contained .NET 8 WPF project with StudyZone.ico app icon and zero external NuGet packages.',
    content: `<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net8.0-windows10.0.19041.0</TargetFramework>
    <UseWPF>true</UseWPF>
    <LangVersion>latest</LangVersion>
    <Nullable>disable</Nullable>
    <ImplicitUsings>disable</ImplicitUsings>
    <AssemblyName>StudyZone</AssemblyName>
    <RootNamespace>StudyZone</RootNamespace>
    <ApplicationIcon>Assets\\StudyZone.ico</ApplicationIcon>
    <Version>2.0.0</Version>
    <Authors>Kajol Sardar</Authors>
    <Company>Study Zone</Company>
    <Product>Study Zone — Ebook &amp; PDF Reader</Product>
    <RuntimeIdentifier>win-x64</RuntimeIdentifier>
    <SelfContained>true</SelfContained>
    <PublishReadyToRun>true</PublishReadyToRun>
    <TieredPGO>true</TieredPGO>
  </PropertyGroup>

  <ItemGroup>
    <Resource Include="Assets\\StudyZone.ico" />
    <Resource Include="Assets\\StudyZone.png" />
  </ItemGroup>
</Project>`,
  },
  {
    path: 'Services/PdfRenderService.cs',
    language: 'csharp',
    description: 'Native Windows 10/11 WinRT PDF engine (Windows.Data.Pdf) with LRU cache and full-page pixel inversion.',
    content: `// Full source is included directly in the repository under /windows-app/Services/PdfRenderService.cs
// Uses Windows.Data.Pdf.PdfDocument (built into Windows 10 & 11) with zero external DLL crashes.
// Supports text PDFs, scanned image PDFs, high-DPI rendering, password detection, and ColorEffectsProcessor.`,
  },
  {
    path: 'Services/BookParser.cs',
    language: 'csharp',
    description: 'Multi-format reader supporting PDF, EPUB (OPF spine order), CBZ comic archives, FB2, HTML, RTF, TXT, MD, CSV, JSON, and XML.',
    content: `// Full source is included directly in the repository under /windows-app/Services/BookParser.cs
// Zero external NuGet dependencies: uses built-in System.IO.Compression, System.Xml.Linq, and smart Unicode decoding.`,
  },
  {
    path: 'Services/ColorEffectsProcessor.cs',
    language: 'csharp',
    description: 'Full-page WriteableBitmap pixel processor for text, photos, charts, CBZ pages, and scanned PDFs.',
    content: `// Full source is included directly in the repository under /windows-app/Services/ColorEffectsProcessor.cs
// Modes: Original, PureDark, EyeProtection, FullInvert, Sepia, Grayscale, Custom + Brightness/Contrast/Intensity.`,
  },
  {
    path: 'Installer/StudyZone_Modern.iss',
    language: 'ini',
    description: 'Inno Setup 6 script for StudyZone_Setup_Win10_11_x64.exe with StudyZone.ico and optional Open With file associations.',
    content: `; Full script is included directly in /windows-app/Installer/StudyZone_Modern.iss
; MinVersion=10.0.17763 | ArchitecturesAllowed=x64compatible
; SetupIconFile=..\\Assets\\StudyZone.ico
; OutputBaseFilename=StudyZone_Setup_Win10_11_x64`,
  },
  {
    path: '.github/workflows/build-windows.yml',
    language: 'yaml',
    description: 'GitHub Actions workflow that builds self-contained StudyZone_Setup_Win10_11_x64.exe and Portable ZIP automatically.',
    content: `name: Build Study Zone Windows 10/11 EXE
on:
  push:
    branches: [ "main" ]
  workflow_dispatch:
# Full workflow lives at /.github/workflows/build-windows.yml
# Produces:
#   - StudyZone_Setup_Win10_11_x64.exe (self-contained installer)
#   - StudyZone_Portable_Win10_11_x64.zip (portable StudyZone.exe)`,
  },
  {
    path: 'README.md',
    language: 'markdown',
    description: 'Windows 10/11+ x64 build & installation instructions (Bengali + English).',
    content: `# Study Zone v2.0 — Windows 10 / 11+ (x64) Ebook & PDF Reader

Created by **Kajol Sardar** · App Developer: **Kajol Sir**
- Facebook: https://www.facebook.com/kajol.bro100
- TikTok: Kajol_Sardar
- Telegram: ksbd100

## Supported Formats
PDF (native Windows WinRT renderer + full-page color inversion), EPUB, CBZ, FB2, HTML, HTM, XHTML, RTF, TXT, MD, CSV, JSON, and XML.

## Install
1. Sync this repository to GitHub.
2. Open **Actions** -> **Build Study Zone Windows 10/11 EXE**.
3. Download \`StudyZone_Setup_Win10_11_x64.exe\` from **Releases** or **Artifacts**.
4. Double-click to install (no separate .NET runtime required!).
`,
  },
];

export async function downloadWin11SourceZip(): Promise<void> {
  const zip = new JSZip();
  for (const file of WIN11_PACKAGE_FILES) {
    zip.file(file.path, file.content);
  }
  const blob = await zip.generateAsync({ type: 'blob' });
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = 'StudyZone-Win10-11-x64-Summary.zip';
  document.body.appendChild(link);
  link.click();
  document.body.removeChild(link);
  setTimeout(() => URL.revokeObjectURL(url), 3000);
}
