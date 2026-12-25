using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Facturation.Contracts.Shop;

namespace Facturation.App.Views.Replica.Photos;

/// <summary>Makes any picture a small upright JPEG. Drawing it again also leaves behind what phones hide in a photo, such as where it was taken.</summary>
internal static class PhotoShrinker
{
    private const int LongestSide = 1280;
    private const double MostPixels = 120e6;
    private const string TurnQuery = "/app1/ifd/{ushort=274}";
    private static readonly int[] Qualities = { 82, 70, 55, 40, 25 };

    /// <summary>The small picture, or null when the bytes are not a picture this PC can read. May run on any thread.</summary>
    internal static byte[] ToJpeg(byte[] bytes)
    {
        try
        {
            var small = Read(bytes);
            foreach (var quality in Qualities)
            {
                var encoder = new JpegBitmapEncoder { QualityLevel = quality };
                encoder.Frames.Add(BitmapFrame.Create(small));
                using var stream = new MemoryStream();
                encoder.Save(stream);
                if (stream.Length <= PhotoRules.LargestPhoto)
                {
                    return stream.ToArray();
                }
            }

            return null;
        }
        catch (Exception ex) when (ex is NotSupportedException or FormatException or IOException or ArgumentException or InvalidOperationException or COMException or OverflowException or OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary>A stored picture for the screen, or null when it cannot be read.</summary>
    /// <param name="jpeg">The picture.</param>
    /// <param name="width">The width it is shown at.</param>
    internal static BitmapSource ToImage(byte[] jpeg, int width)
    {
        try
        {
            return Decode(jpeg, width, 0);
        }
        catch (Exception ex) when (ex is NotSupportedException or FormatException or IOException or ArgumentException or InvalidOperationException or COMException)
        {
            return null;
        }
    }

    private static BitmapSource Read(byte[] bytes)
    {
        // Looks at the size before anything is unpacked: a small file can hold a picture that would fill the memory.
        var frame = BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
        if ((double)frame.PixelWidth * frame.PixelHeight > MostPixels)
        {
            throw new NotSupportedException("The picture is too large.");
        }

        var isWide = frame.PixelWidth >= frame.PixelHeight;
        var side = Math.Min(LongestSide, Math.Max(frame.PixelWidth, frame.PixelHeight));
        var picture = Decode(bytes, isWide ? side : 0, isWide ? 0 : side);
        var turn = TurnOf(frame);
        return turn == 0 ? picture : new TransformedBitmap(picture, new RotateTransform(turn));
    }

    private static BitmapSource Decode(byte[] bytes, int width, int height)
    {
        var picture = new BitmapImage();
        picture.BeginInit();
        picture.CacheOption = BitmapCacheOption.OnLoad;
        picture.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        picture.DecodePixelWidth = width;
        picture.DecodePixelHeight = height;
        picture.StreamSource = new MemoryStream(bytes);
        picture.EndInit();
        picture.Freeze();
        return picture;
    }

    /// <summary>Phones store a photo as the sensor saw it and write beside it how to turn it.</summary>
    private static double TurnOf(BitmapFrame frame)
    {
        try
        {
            return frame.Metadata is BitmapMetadata notes && notes.ContainsQuery(TurnQuery) && notes.GetQuery(TurnQuery) is ushort turn
                ? turn switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 }
                : 0;
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or ArgumentException or COMException)
        {
            return 0; // a kind of picture without such notes
        }
    }
}
