using SkiaSharp;

namespace WeVerein.Api.Services;

/// <summary>Prüft Größe, Format und Dateinamen von Belegen eines Auslagenersatz-Antrags.</summary>
public static class MemberRequestAttachmentValidator
{
    /// <summary>Maximale Größe eines einzelnen Belegs in Bytes.</summary>
    public const int MaximumSizeBytes = 10 * 1024 * 1024;

    /// <summary>Höchstzahl zulässiger Belege je Antrag.</summary>
    public const int MaximumAttachmentCount = 5;

    /// <summary>Maximale Länge des Beschreibungstexts in Zeichen.</summary>
    public const int MaximumNoteLength = 1000;

    /// <summary>Höchstbetrag eines Auslagenersatz-Antrags in Euro.</summary>
    public const decimal MaximumAmount = 999999.99m;

    /// <summary>Erkennt ausschließlich PDF- und JPEG-Dateien anhand ihres Inhalts und lehnt andere oder beschädigte Dateien ab.</summary>
    public static bool TryValidate(byte[] data, out string? contentType, out string? error, out bool tooLarge)
    {
        contentType = null;
        error = null;
        tooLarge = false;
        if (data.Length > MaximumSizeBytes)
        {
            error = "Ein Beleg darf höchstens 10 MiB groß sein.";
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
        if (codec is not null && codec.EncodedFormat == SKEncodedImageFormat.Jpeg)
        {
            using var bitmap = SKBitmap.Decode(skData);
            if (bitmap is not null)
            {
                contentType = "image/jpeg";
                return true;
            }
        }
        contentType = null;
        error = "Es sind ausschließlich PDF- und JPG/JPEG-Dateien zulässig.";
        return false;
    }

    /// <summary>Kürzt einen Dateinamen auf den reinen Namen ohne Pfad- und Steuerzeichen oder vergibt einen sicheren Ersatznamen.</summary>
    public static string SanitizeFileName(string? fileName, string contentType)
    {
        var candidate = new string((fileName ?? "").Where(character => !char.IsControl(character)).ToArray());
        candidate = Path.GetFileName(candidate).Trim().TrimEnd('.');
        if (candidate.Length > 255) candidate = candidate[^255..];
        if (string.IsNullOrWhiteSpace(candidate))
            candidate = contentType == "application/pdf" ? "beleg.pdf" : "beleg.jpg";
        return candidate;
    }
}
