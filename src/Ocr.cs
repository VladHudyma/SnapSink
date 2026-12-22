using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace SnapSink
{
    /// <summary>The offline OCR built into Windows. It reads only languages installed in the system.</summary>
    public static class Ocr
    {
        public static string[] Languages => OcrEngine.AvailableRecognizerLanguages.Select(l => l.DisplayName).ToArray();
        public static bool HasRuAndEn => Tag("ru") != null && Tag("en") != null;

        static Language Tag(string prefix) => OcrEngine.AvailableRecognizerLanguages
            .FirstOrDefault(l => l.LanguageTag.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

        public static async Task<string> Read(byte[] file)
        {
            var ru = Tag("ru");
            var en = Tag("en");
            var first = ru ?? en;
            var engine = first != null ? OcrEngine.TryCreateFromLanguage(first) : OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine == null) return "";

            using (var ms = new MemoryStream(file))
            {
                var decoder = await BitmapDecoder.CreateAsync(ms.AsRandomAccessStream());
                double w = decoder.PixelWidth, h = decoder.PixelHeight, max = OcrEngine.MaxImageDimension;
                // Screen text is small for the recognizer: doubling helps, and the engine rejects anything over its limit.
                var scale = Math.Min(w < 2000 ? 2 : 1, max / Math.Max(w, h));
                var transform = new BitmapTransform
                {
                    ScaledWidth = (uint)Math.Max(1, w * scale),
                    ScaledHeight = (uint)Math.Max(1, h * scale),
                    InterpolationMode = BitmapInterpolationMode.Cubic,
                };
                using (var bmp = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                           transform, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage))
                {
                    var text = Join(await engine.RecognizeAsync(bmp));
                    // The Russian model also reads Latin, but worse. Mostly Latin text gets a second pass in English.
                    if (ru != null && en != null && IsMostlyLatin(text))
                        text = Join(await OcrEngine.TryCreateFromLanguage(en).RecognizeAsync(bmp));
                    return text;
                }
            }
        }

        static string Join(OcrResult r) => string.Join("\n", r.Lines.Select(l => l.Text));

        static bool IsMostlyLatin(string s)
        {
            int cyr = s.Count(c => c >= 'А' && c <= 'я'), lat = s.Count(c => c >= 'A' && c <= 'z' && char.IsLetter(c));
            return lat > cyr * 4;
        }
    }
}
