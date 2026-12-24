using SkiaSharp;

namespace WeVerein.Api.Services;

/// <summary>Prüft Größe und tatsächliches Format hochgeladener Mandatsformulare.</summary>
public static class MandateDocumentValidator
{
    public const int MaximumSizeBytes = 10 * 1024 * 1024;

    /// <summary>Erkennt PDF-, PNG-, JPEG- und WebP-Dateien anhand ihres Inhalts und lehnt andere oder beschädigte Dateien ab.</summary>
    public static bool TryValidate(byte[] data, out string? contentType, out string? error, out bool tooLarge)
    {
        contentType = null;
        error = null;
        tooLarge = false;
        if (data.Length > MaximumSizeBytes)
        {
            error = "Das Mandatsformular darf höchstens 10 MiB groß sein.";
            tooLarge = true;
            return false;
        }
        if (data.Length >= 5 && data[0] == '%' && data[1] == 'P' && data[2] == 'D' && data[3] == 'F' && data[4] == '-')
        {
            contentType = "application/pdf";
            return true;
        }
        using var skData = SKData.CreateCopy(data);
        using var codec = SKCodec.Create(skData);
        if (codec is not null)
        {
            contentType = codec.EncodedFormat switch
            {
                SKEncodedImageFormat.Png => "image/png",
                SKEncodedImageFormat.Jpeg => "image/jpeg",
                SKEncodedImageFormat.Webp => "image/webp",
                _ => null
            };
            using var bitmap = SKBitmap.Decode(skData);
            if (contentType is not null && bitmap is not null) return true;
        }
        contentType = null;
        error = "Es sind ausschließlich PDF-, PNG-, JPEG- und WebP-Dateien zulässig.";
        return false;
    }
}
