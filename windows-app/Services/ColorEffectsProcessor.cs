using System;
using System.Threading.Tasks;
using System.Windows;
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
    /// High-speed full-page pixel processor operating on the final rendered page bitmap.
    /// Transforms text, photographs, charts, diagrams, and scanned pages uniformly.
    /// Never modifies source book/PDF files. Compatible with .NET Framework 4.8 and .NET 8.
    /// </summary>
    public static class ColorEffectsProcessor
    {
        private static double Clamp(double value, double min, double max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        public static WriteableBitmap Apply(BitmapSource source, ColorEffectSettings settings)
        {
            FormatConvertedBitmap formatted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            int width = formatted.PixelWidth;
            int height = formatted.PixelHeight;
            int stride = width * 4;
            byte[] buffer = new byte[stride * height];
            formatted.CopyPixels(buffer, stride, 0);

            bool isNeutral =
                settings.Mode == ReadingMode.Original &&
                Math.Abs(settings.Brightness - 1.0) < 0.01 &&
                Math.Abs(settings.Contrast - 1.0) < 0.01 &&
                Math.Abs(settings.ColorIntensity - 1.0) < 0.01;

            if (!isNeutral)
            {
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
                                r += ((255.0 - r) - r) * inv;
                                g += ((255.0 - g) - g) * inv;
                                b += ((255.0 - b) - b) * inv;
                                break;

                            case ReadingMode.PureDark:
                            {
                                double lum = (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255.0;
                                double ir = 255.0 - r;
                                double ig = 255.0 - g;
                                double ib = 255.0 - b;
                                double tr = ir < 38.0 ? ir * 0.18 : ir * 0.98 + 4.0;
                                double tg = ig < 38.0 ? ig * 0.18 : ig * 0.98 + 4.0;
                                double tb = ib < 38.0 ? ib * 0.18 : ib * 0.98 + 6.0;
                                if (lum > 0.92)
                                {
                                    double push = (lum - 0.92) / 0.08;
                                    tr *= (1.0 - push);
                                    tg *= (1.0 - push);
                                    tb *= (1.0 - push);
                                }
                                r += (tr - r) * inv;
                                g += (tg - g) * inv;
                                b += (tb - b) * inv;
                                break;
                            }

                            case ReadingMode.EyeProtection:
                                r += ((r * 0.96 + 8.0) - r) * sat;
                                g += ((g * 0.91 + 4.0) - g) * sat;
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

                        r = ((r * bright) - 128.0) * contrast + 128.0;
                        g = ((g * bright) - 128.0) * contrast + 128.0;
                        b = ((b * bright) - 128.0) * contrast + 128.0;

                        buffer[i] = (byte)Clamp(b, 0.0, 255.0);
                        buffer[i + 1] = (byte)Clamp(g, 0.0, 255.0);
                        buffer[i + 2] = (byte)Clamp(r, 0.0, 255.0);
                    }
                });
            }

            WriteableBitmap output = new WriteableBitmap(width, height, formatted.DpiX, formatted.DpiY, PixelFormats.Bgra32, null);
            output.WritePixels(new Int32Rect(0, 0, width, height), buffer, stride, 0);
            output.Freeze();
            return output;
        }
    }
}
