using System.IO;
using System.Windows.Media.Imaging;

namespace CalendarCR;

public static class Wallpaper
{
    public static bool IsReadError(Exception ex) => ex is IOException or UnauthorizedAccessException
        or InvalidDataException or NotSupportedException or ArgumentException or FormatException
        or InvalidOperationException or System.Runtime.InteropServices.COMException;

    public static byte[] Read(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length is <= 0 or > AppearanceStore.MaxImageBytes)
            throw new InvalidDataException("请选择 24 MB 以内的图片。");
        byte[] bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    public static BitmapSource Decode(byte[] data)
    {
        using var stream = new MemoryStream(data, writable: false);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        if (decoder is not (JpegBitmapDecoder or PngBitmapDecoder or BmpBitmapDecoder))
            throw new InvalidDataException("请选择 PNG、JPG 或 BMP 图片。");
        var frame = decoder.Frames[0];
        int w = frame.PixelWidth, h = frame.PixelHeight;
        if (w <= 0 || h <= 0 || (long)w * h > 64000000)
            throw new InvalidDataException("图片尺寸过大，请先缩小到 6400 万像素以内。");

        // 按需缩小大图，加载完成后关闭流，不占用原文件。
        stream.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        if (Math.Max(w, h) > 2560)
        {
            if (w > h) image.DecodePixelWidth = 2560;
            else image.DecodePixelHeight = 2560;
        }
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
