using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Facturation.App.Views.Replica.Documents;

/// <summary>
/// Writes pages to a PDF file. Each page is stored as a picture at 200 dots per inch: it prints exactly like the preview,
/// but its text cannot be selected or searched.
/// </summary>
internal static class PdfFile
{
    private const double Dpi = 200;

    /// <summary>Writes the pages.</summary>
    /// <param name="stream">Where to write; it must be able to tell its position.</param>
    /// <param name="pages">The measured pages.</param>
    internal static void Write(Stream stream, IReadOnlyList<FrameworkElement> pages)
    {
        var offsets = new List<long>();
        void Text(string text)
        {
            var bytes = Encoding.ASCII.GetBytes(text);
            stream.Write(bytes, 0, bytes.Length);
        }

        void Begin()
        {
            offsets.Add(stream.Position);
            Text(offsets.Count.ToString(CultureInfo.InvariantCulture) + " 0 obj\n");
        }

        Text("%PDF-1.4\n");
        Begin();
        Text("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        Begin();
        var kids = new StringBuilder();
        for (var i = 0; i < pages.Count; i++)
        {
            kids.Append(3 + i * 3).Append(" 0 R ");
        }

        Text($"<< /Type /Pages /Count {pages.Count} /Kids [ {kids}] >>\nendobj\n");
        for (var i = 0; i < pages.Count; i++)
        {
            var width = Points(pages[i].ActualWidth);
            var height = Points(pages[i].ActualHeight);
            var (picture, pixelWidth, pixelHeight) = Draw(pages[i]);
            var drawing = $"q {width} 0 0 {height} 0 0 cm /Im0 Do Q";
            Begin();
            Text($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {width} {height}] /Resources << /XObject << /Im0 {5 + i * 3} 0 R >> >> /Contents {4 + i * 3} 0 R >>\nendobj\n");
            Begin();
            Text($"<< /Length {drawing.Length} >>\nstream\n{drawing}\nendstream\nendobj\n");
            Begin();
            Text($"<< /Type /XObject /Subtype /Image /Width {pixelWidth} /Height {pixelHeight} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {picture.Length} >>\nstream\n");
            stream.Write(picture, 0, picture.Length);
            Text("\nendstream\nendobj\n");
        }

        var table = stream.Position;
        Text($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            Text(offset.ToString("0000000000", CultureInfo.InvariantCulture) + " 00000 n \n");
        }

        Text($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
    }

    private static string Points(double units) => (units * 72 / 96).ToString("0.##", CultureInfo.InvariantCulture);

    private static (byte[] Picture, int Width, int Height) Draw(FrameworkElement page)
    {
        var bitmap = new RenderTargetBitmap((int)(page.ActualWidth * Dpi / 96), (int)(page.ActualHeight * Dpi / 96), Dpi, Dpi, PixelFormats.Pbgra32);
        bitmap.Render(page);
        var encoder = new JpegBitmapEncoder { QualityLevel = 92 };
        encoder.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(bitmap, PixelFormats.Rgb24, null, 0)));
        using var memory = new MemoryStream();
        encoder.Save(memory);
        return (memory.ToArray(), bitmap.PixelWidth, bitmap.PixelHeight);
    }
}
