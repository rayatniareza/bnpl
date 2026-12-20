using SkiaSharp;

namespace RY.DocumentImages;

public static class DocumentImageValidator
{
    /// <summary>Validates an already size-bounded JPEG or PNG and returns its canonical media type.</summary>
    /// <exception cref="ImageValidationException">The name, declared type, or image content is invalid.</exception>
    public static string Validate(byte[] bytes, string contentType, string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || fileName.Length > 255 || fileName.StartsWith('.') ||
            fileName.Contains("..", StringComparison.Ordinal) || fileName.Any(c => char.IsControl(c) || c is '/' or '\\' or ':'))
            throw new ImageValidationException("document.invalid_file_name");

        var expected = Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".jpeg" or ".jpg" => "image/jpeg",
            _ => throw new ImageValidationException("document.unsupported_type")
        };
        if (!expected.Equals(contentType, StringComparison.OrdinalIgnoreCase))
            throw new ImageValidationException("document.unsupported_type");

        var png = expected == "image/png";
        var validEnvelope = png
            ? bytes is [137, 80, 78, 71, 13, 10, 26, 10, .., 0, 0, 0, 0, 73, 69, 78, 68, 174, 66, 96, 130]
            : bytes is [255, 216, 255, .., 255, 217];
        if (!validEnvelope) throw new ImageValidationException("document.invalid_image");

        using var codec = SKCodec.Create(new MemoryStream(bytes, writable: false));
        if (codec is null || codec.EncodedFormat != (png ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg))
            throw new ImageValidationException("document.invalid_image");
        var info = codec.Info;
        if (info.Width is <= 0 or > 6000 || info.Height is <= 0 or > 6000 ||
            (long)info.Width * info.Height > 16_000_000 || codec.FrameCount > 1)
            throw new ImageValidationException("document.invalid_image");

        var output = new SKImageInfo(info.Width, info.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var pixels = new SKBitmap(output);
        if (codec.GetPixels(output, pixels.GetPixels()) != SKCodecResult.Success)
            throw new ImageValidationException("document.invalid_image");
        return expected;
    }
}
