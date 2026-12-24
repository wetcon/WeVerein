using SkiaSharp;

namespace WeVerein.Api.Services;

/// <summary>Prüft Format, Größe und Abmessungen von Vereinslogos vor dem Speichern.</summary>
public static class OrganizationLogoImageValidator
{
    public const int MaximumSizeBytes = 2 * 1024 * 1024;
    public const int MaximumDimension = 2048;

    /// <summary>Validiert ein Bild vollständig und ermittelt dessen Medientyp anhand des Bildformats.</summary>
    /// <param name="imageData">Die vom Client übermittelten Bilddaten.</param>
    /// <param name="contentType">Der erkannte Medientyp, wenn das Bild gültig ist.</param>
    /// <param name="error">Eine verständliche Validierungsmeldung bei ungültigen Daten.</param>
    /// <param name="tooLarge">Gibt an, ob die Dateigrößengrenze überschritten wurde.</param>
    /// <returns>True, wenn die Bilddaten einem unterstützten und vollständig lesbaren Bild entsprechen.</returns>
    public static bool TryValidate(
        byte[] imageData,
        out string? contentType,
        out string? error,
        out bool tooLarge)
    {
        contentType = null;
        error = null;
        tooLarge = false;

        if (imageData.Length > MaximumSizeBytes)
        {
            error = "Das Vereinslogo darf höchstens 2 MiB groß sein.";
            tooLarge = true;
            return false;
        }

        using var data = SKData.CreateCopy(imageData);
        using var codec = SKCodec.Create(data);
        if (codec is null)
        {
            error = "Die Datei enthält kein gültiges Bild.";
            return false;
        }

        contentType = codec.EncodedFormat switch
        {
            SKEncodedImageFormat.Png => "image/png",
            SKEncodedImageFormat.Jpeg => "image/jpeg",
            SKEncodedImageFormat.Webp => "image/webp",
            _ => null
        };
        if (contentType is null)
        {
            error = "Es sind ausschließlich PNG-, JPEG- und WebP-Bilder zulässig.";
            return false;
        }

        if (codec.Info.Width > MaximumDimension || codec.Info.Height > MaximumDimension)
        {
            error = "Breite und Höhe dürfen jeweils höchstens 2048 Pixel betragen.";
            return false;
        }

        using var decodedImage = SKBitmap.Decode(data);
        if (decodedImage is null)
        {
            contentType = null;
            error = "Die Datei enthält kein gültiges Bild.";
            return false;
        }

        return true;
    }
}
