using System.Windows;
using System.Windows.Media;
using QRCoder;

namespace Facturation.App.Views.Replica.Photos;

/// <summary>Draws a QR code as sharp squares, with the white border phones need around it.</summary>
internal static class QrPicture
{
    /// <summary>The code for a text.</summary>
    internal static ImageSource Draw(string text)
    {
        using var data = QRCodeGenerator.GenerateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var rows = data.ModuleMatrix;
        var dark = new GeometryGroup { FillRule = FillRule.Nonzero };
        for (var y = 0; y < rows.Count; y++)
        {
            for (var x = 0; x < rows[y].Count; x++)
            {
                if (rows[y][x])
                {
                    dark.Children.Add(new RectangleGeometry(new Rect(x, y, 1, 1)));
                }
            }
        }

        var drawing = new DrawingGroup
        {
            Children =
            {
                new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(0, 0, rows.Count, rows.Count))),
                new GeometryDrawing(Brushes.Black, null, dark),
            },
        };
        RenderOptions.SetEdgeMode(drawing, EdgeMode.Aliased);
        var image = new DrawingImage(drawing);
        image.Freeze();
        return image;
    }
}
