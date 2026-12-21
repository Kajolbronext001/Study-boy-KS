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
    description: 'Multi-target WPF project: .NET 8 (Windows 10/11+) AND .NET Framework 4.8 (Windows 7 SP1 / 8 / 8.1 / 10 / 11).',
    content: `<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <!-- Dual target: modern .NET 8 for Win 10/11/future + .NET Framework 4.8 for Win 7 SP1/8/8.1 -->
    <TargetFrameworks>net8.0-windows10.0.19041.0;net48</TargetFrameworks>
    <UseWPF>true</UseWPF>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <AssemblyName>StudyZone</AssemblyName>
    <ApplicationIcon>Assets\\StudyZone.ico</ApplicationIcon>
    <Version>1.0.0</Version>
    <Authors>Kajol Sardar</Authors>
    <Company>Study Zone</Company>
    <Description>Lightweight Universal Windows Ebook &amp; PDF Reader (Win 7 SP1 to Win 11+)</Description>
  </PropertyGroup>

  <PropertyGroup Condition="'$(TargetFramework)' == 'net8.0-windows10.0.19041.0'">
    <RuntimeIdentifier>win-x64</RuntimeIdentifier>
    <ReadyToRun>true</ReadyToRun>
    <TieredPGO>true</TieredPGO>
  </PropertyGroup>

  <ItemGroup Condition="'$(TargetFramework)' == 'net8.0-windows10.0.19041.0'">
    <PackageReference Include="WPF-UI" Version="3.0.5" />
    <PackageReference Include="PDFiumCore" Version="126.0.6461" />
    <PackageReference Include="VersOne.Epub" Version="3.3.2" />
  </ItemGroup>

  <ItemGroup Condition="'$(TargetFramework)' == 'net48'">
    <!-- Lightweight Win7/8 compatible dependencies -->
    <PackageReference Include="VersOne.Epub" Version="3.3.2" />
    <PackageReference Include="PDFiumCore" Version="126.0.6461" />
  </ItemGroup>

  <ItemGroup>
    <Resource Include="Assets\\StudyZone.ico" />
  </ItemGroup>
</Project>`,
  },
  {
    path: 'Services/ColorEffectsProcessor.cs',
    language: 'csharp',
    description: 'Full-page WriteableBitmap pixel processor compatible with both Win 7 (.NET 4.8) and Win 10/11 (.NET 8).',
    content: `using System;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace StudyZone.Services
{
    public enum ReadingMode
    {
        Original,
        PureDark,
        EyeProtection,
        FullInvert,
        Sepia,
        Grayscale,
        Custom
    }

    public sealed class ColorEffectSettings
    {
        public ReadingMode Mode { get; set; } = ReadingMode.Original;
        public double Brightness { get; set; } = 1.0;
        public double Contrast { get; set; } = 1.0;
        public double InversionIntensity { get; set; } = 1.0;
        public double ColorIntensity { get; set; } = 1.0;
        public Color CustomBackground { get; set; } = Color.FromRgb(16, 24, 38);
        public Color CustomText { get; set; } = Color.FromRgb(230, 237, 247);
    }

    /// <summary>
    /// Full-page bitmap color engine for text, photos, charts, and scanned PDFs.
    /// Compatible with Windows 7 SP1 through Windows 11 and future Windows releases.
    /// Never modifies original PDF files.
    /// </summary>
    public static class ColorEffectsProcessor
    {
        private static double Clamp(double v, double min, double max) =>
            v < min ? min : (v > max ? max : v);

        public static WriteableBitmap Apply(WriteableBitmap source, ColorEffectSettings settings)
        {
            if (settings.Mode == ReadingMode.Original &&
                Math.Abs(settings.Brightness - 1.0) < 0.01 &&
                Math.Abs(settings.Contrast - 1.0) < 0.01 &&
                Math.Abs(settings.ColorIntensity - 1.0) < 0.01)
            {
                return source;
            }

            var output = new WriteableBitmap(
                source.PixelWidth, source.PixelHeight,
                source.DpiX, source.DpiY, PixelFormats.Bgra32, null);

            int stride = source.BackBufferStride;
            int height = source.PixelHeight;
            int width = source.PixelWidth;
            byte[] buffer = new byte[stride * height];
            source.CopyPixels(buffer, stride, 0);

            double inv = Clamp(settings.InversionIntensity, 0.0, 1.0);
            double sat = Clamp(settings.ColorIntensity, 0.0, 1.5);
            double bright = Clamp(settings.Brightness, 0.2, 2.2);
            double contrast = Clamp(settings.Contrast, 0.2, 2.5);

            Parallel.For(0, height, y =>
            {
                int rowStart = y * stride;
                for (int x = 0; x < width; x++)
                {
                    int i = rowStart + x * 4;
                    double b = buffer[i];
                    double g = buffer[i + 1];
                    double r = buffer[i + 2];

                    switch (settings.Mode)
                    {
                        case ReadingMode.FullInvert:
                            r += ((255 - r) - r) * inv;
                            g += ((255 - g) - g) * inv;
                            b += ((255 - b) - b) * inv;
                            break;

                        case ReadingMode.PureDark:
                        {
                            double lum = (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255.0;
                            double ir = 255 - r, ig = 255 - g, ib = 255 - b;
                            double tr = ir < 38 ? ir * 0.18 : ir * 0.98 + 4;
                            double tg = ig < 38 ? ig * 0.18 : ig * 0.98 + 4;
                            double tb = ib < 38 ? ib * 0.18 : ib * 0.98 + 6;
                            if (lum > 0.92)
                            {
                                double push = (lum - 0.92) / 0.08;
                                tr *= (1 - push); tg *= (1 - push); tb *= (1 - push);
                            }
                            r += (tr - r) * inv;
                            g += (tg - g) * inv;
                            b += (tb - b) * inv;
                            break;
                        }

                        case ReadingMode.EyeProtection:
                            r += ((r * 0.96 + 8) - r) * sat;
                            g += ((g * 0.91 + 4) - g) * sat;
                            b += ((b * 0.74) - b) * sat;
                            break;

                        case ReadingMode.Sepia:
                        {
                            double sr = 0.393 * r + 0.769 * g + 0.189 * b;
                            double sg = 0.349 * r + 0.686 * g + 0.168 * b;
                            double sb = 0.272 * r + 0.534 * g + 0.131 * b;
                            double blend = Math.Min(1.0, sat);
                            r += (sr - r) * blend;
                            g += (sg - g) * blend;
                            b += (sb - b) * blend;
                            break;
                        }

                        case ReadingMode.Grayscale:
                        {
                            double luma = 0.2126 * r + 0.7152 * g + 0.0722 * b;
                            double blend = Math.Min(1.0, sat);
                            r += (luma - r) * blend;
                            g += (luma - g) * blend;
                            b += (luma - b) * blend;
                            break;
                        }

                        case ReadingMode.Custom:
                        {
                            double lum = (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255.0;
                            double tr = settings.CustomText.R + (settings.CustomBackground.R - settings.CustomText.R) * lum;
                            double tg = settings.CustomText.G + (settings.CustomBackground.G - settings.CustomText.G) * lum;
                            double tb = settings.CustomText.B + (settings.CustomBackground.B - settings.CustomText.B) * lum;
                            r += (tr - r) * inv;
                            g += (tg - g) * inv;
                            b += (tb - b) * inv;
                            break;
                        }
                    }

                    r = ((r * bright) - 128) * contrast + 128;
                    g = ((g * bright) - 128) * contrast + 128;
                    b = ((b * bright) - 128) * contrast + 128;

                    buffer[i] = (byte)Clamp(b, 0, 255);
                    buffer[i + 1] = (byte)Clamp(g, 0, 255);
                    buffer[i + 2] = (byte)Clamp(r, 0, 255);
                }
            });

            output.WritePixels(new System.Windows.Int32Rect(0, 0, width, height), buffer, stride, 0);
            output.Freeze();
            return output;
        }
    }
}`,
  },
  {
    path: 'Installer/StudyZone_Modern.iss',
    language: 'ini',
    description: 'Inno Setup 6 script for StudyZone_Setup_Win10_11_x64.exe (.NET 8, Windows 10/11 & future Windows).',
    content: `; Study Zone — Modern Windows 10 / 11 / Future x64 Installer
#define MyAppName "Study Zone"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "Kajol Sardar"
#define MyAppExeName "StudyZone.exe"

[Setup]
AppId={{8F2A91B4-6B31-4E57-A0B2-179784558100}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\\{#MyAppName}
DefaultGroupName={#MyAppName}
MinVersion=10.0.14393
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\\artifacts
OutputBaseFilename=StudyZone_Setup_Win10_11_x64
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes

[Files]
Source: "..\\publish\\win10-11-x64\\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\\{#MyAppName}"; Filename: "{app}\\{#MyAppExeName}"
Name: "{autodesktop}\\{#MyAppName}"; Filename: "{app}\\{#MyAppExeName}"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Run]
Filename: "{app}\\{#MyAppExeName}"; Description: "Launch Study Zone"; Flags: nowait postinstall skipifsilent`,
  },
  {
    path: 'Installer/StudyZone_Legacy_Win7_8.iss',
    language: 'ini',
    description: 'Inno Setup 6 script for StudyZone_Setup_Win7_8_Legacy.exe (.NET Framework 4.8 — Windows 7 SP1, 8, 8.1, 10, 11).',
    content: `; Study Zone — Universal Legacy Installer (Windows 7 SP1 / 8 / 8.1 / 10 / 11)
#define MyAppName "Study Zone"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "Kajol Sardar"
#define MyAppExeName "StudyZone.exe"

[Setup]
AppId={{8F2A91B4-6B31-4E57-A0B2-179784558101}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\\{#MyAppName}
DefaultGroupName={#MyAppName}
; Supports Windows 7 SP1 (6.1sp1), Windows 8, 8.1, 10, 11 (32-bit & 64-bit)
MinVersion=6.1sp1
OutputDir=..\\artifacts
OutputBaseFilename=StudyZone_Setup_Win7_8_Legacy
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes

[Files]
Source: "..\\publish\\win7-8-legacy\\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\\{#MyAppName}"; Filename: "{app}\\{#MyAppExeName}"
Name: "{autodesktop}\\{#MyAppName}"; Filename: "{app}\\{#MyAppExeName}"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Run]
Filename: "{app}\\{#MyAppExeName}"; Description: "Launch Study Zone"; Flags: nowait postinstall skipifsilent`,
  },
  {
    path: '.github/workflows/build-windows.yml',
    language: 'yaml',
    description: 'Free GitHub Actions workflow that builds BOTH Windows 10/11 (.NET 8) AND Windows 7/8/8.1 (.NET 4.8) EXE installers automatically.',
    content: `name: Build Study Zone Windows Installers

on:
  push:
    branches: [ "main" ]
  workflow_dispatch:

permissions:
  contents: write

jobs:
  build-all-windows:
    runs-on: windows-latest

    steps:
      - name: Checkout source
        uses: actions/checkout@v4

      - name: Setup .NET 8 SDK
        uses: actions/setup-dotnet@v4
        with:
          dotnet-version: '8.0.x'

      - name: Install Inno Setup 6
        run: choco install innosetup --no-progress -y

      - name: Publish Modern Build (Windows 10 / 11 / Future x64)
        run: |
          dotnet publish StudyZone.csproj -c Release -f net8.0-windows10.0.19041.0 -r win-x64 --self-contained false -o publish/win10-11-x64

      - name: Publish Legacy Build (Windows 7 SP1 / 8 / 8.1 / 10 / 11)
        run: |
          dotnet publish StudyZone.csproj -c Release -f net48 -o publish/win7-8-legacy

      - name: Compile StudyZone_Setup_Win10_11_x64.exe
        run: |
          & "C:\\Program Files (x86)\\Inno Setup 6\\ISCC.exe" Installer\\StudyZone_Modern.iss

      - name: Compile StudyZone_Setup_Win7_8_Legacy.exe
        run: |
          & "C:\\Program Files (x86)\\Inno Setup 6\\ISCC.exe" Installer\\StudyZone_Legacy_Win7_8.iss

      - name: Log actual installer sizes
        shell: pwsh
        run: |
          Get-ChildItem "artifacts/*.exe" | ForEach-Object {
            $mb = [math]::Round($_.Length / 1MB, 2)
            Write-Host "$($_.Name): $mb MB ($($_.Length) bytes)"
          }

      - name: Upload Windows Installers Artifact
        uses: actions/upload-artifact@v4
        with:
          name: StudyZone_Windows_Installers
          path: artifacts/*.exe
          retention-days: 90`,
  },
  {
    path: 'README.md',
    language: 'markdown',
    description: 'বাংলা ও ইংরেজিতে সহজ GitHub Actions গাইড।',
    content: `# Study Zone — Universal Windows Ebook & PDF Reader

Created by **Kajol Sardar** · App Developer: **Kajol Sir**
- Facebook: https://www.facebook.com/kajol.bro100
- TikTok: Kajol_Sardar
- Telegram: ksbd100

## Windows Compatibility
- **Windows 10, Windows 11 & Future Windows (64-bit):** \`StudyZone_Setup_Win10_11_x64.exe\` (.NET 8 WPF)
- **Windows 7 SP1, Windows 8, Windows 8.1, 10, 11:** \`StudyZone_Setup_Win7_8_Legacy.exe\` (.NET Framework 4.8 WPF)

*(Note: Official Microsoft Windows 12 is not released yet, and .NET 8 / WPF apps run seamlessly on Windows 10, 11, and future Windows versions.)*

## GitHub দিয়ে ফ্রি EXE বানানোর সহজ নিয়ম
1. https://github.com এ গিয়ে Sign in করুন।
2. ডান উপরের **+** বাটন থেকে **New repository** সিলেক্ট করুন -> নাম দিন \`study-zone\` -> **Create repository**।
3. **uploading an existing file** ক্লিক করে আনজিপ করা সব ফাইল আপলোড করুন (\`.github\` ফোল্ডারসহ)।
4. উপরের **Actions** ট্যাবে যান -> বিল্ড শেষ হলে সবুজ টিক চিহ্ন দেখাবে (~২-৩ মিনিট)।
5. ক্লিক করে **StudyZone_Windows_Installers** ডাউনলোড করুন, আনজিপ করুন এবং আপনার Windows ভার্সন অনুযায়ী \`.exe\` রান করে ইনস্টল করুন!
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
  link.download = 'StudyZone-Windows-7-to-11-Source.zip';
  document.body.appendChild(link);
  link.click();
  document.body.removeChild(link);
  setTimeout(() => URL.revokeObjectURL(url), 3000);
}
