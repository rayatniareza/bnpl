using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using RY.Customers.Application;
using RY.Customers.Infrastructure;
using RY.Customers.Infrastructure.Storage;
using SkiaSharp;

namespace RY.UnitTests;

public class StorageTests
{
    private static byte[] Image(SKEncodedImageFormat format = SKEncodedImageFormat.Png, int width = 8)
    {
        using var bitmap = new SKBitmap(width, 8);
        bitmap.Erase(SKColors.White);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 90);
        return data.ToArray();
    }

    private static CustomersDbContext Context() => new(new DbContextOptionsBuilder<CustomersDbContext>().UseNpgsql().Options);

    [Theory]
    [InlineData("test.PNG", "image/png", SKEncodedImageFormat.Png)]
    [InlineData("test.jpeg", "image/jpeg", SKEncodedImageFormat.Jpeg)]
    [InlineData("test.jpg", "image/jpeg", SKEncodedImageFormat.Jpeg)]
    public async Task Stages_fresh_keys_and_hashes_original_bytes_without_committing(string name, string mime, SKEncodedImageFormat format)
    {
        await using var db = Context();
        var bytes = Image(format);
        var storage = new PostgresDocumentStorage(db, new ConfigurationBuilder().Build(), []);
        var first = await storage.StageAsync(new MemoryStream(bytes), mime, name, default);
        var next = await storage.StageAsync(new MemoryStream(bytes), mime, name, default);
        Assert.NotEqual(first.Key, next.Key);
        Assert.Equal(mime, first.ContentType);
        Assert.Equal(bytes.Length, first.SizeBytes);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), first.Sha256);
        Assert.Equal(2, db.ChangeTracker.Entries().Count(e => e.State == EntityState.Added));
    }

    [Theory]
    [InlineData("../test.png", "image/png")]
    [InlineData("..\\test.png", "image/png")]
    [InlineData("file.png.exe", "image/png")]
    [InlineData("file.png", "image/jpeg")]
    [InlineData("file.jpg", "image/jpeg")]
    public void Rejects_unsafe_names_and_type_mismatch(string fileName, string mime) =>
        Assert.Throws<DocumentValidationException>(() => DocumentImage.Validate(Image(), mime, fileName));

    [Fact]
    public void Rejects_empty_truncated_undecodable_or_excessive_images()
    {
        var png = Image();
        byte[] fake = [.. png[..8], .. png[^12..]];
        foreach (var bytes in new[] { Array.Empty<byte>(), png[..^1], fake, Image(width: 6001) })
            Assert.Throws<DocumentValidationException>(() => DocumentImage.Validate(bytes, "image/png", "test.png"));
    }

    [Fact]
    public async Task Enforces_stream_limit_then_scanner_before_staging()
    {
        await using var db = Context();
        var bytes = Image();
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        config["Documents:MaxBytes"] = bytes.Length.ToString();
        var storage = new PostgresDocumentStorage(db, config, [new RejectScanner()]);
        var rejected = await Assert.ThrowsAsync<DocumentValidationException>(() =>
            storage.StageAsync(new MemoryStream(bytes), "image/png", "test.png", default));
        Assert.Equal("document.invalid_image", rejected.Code);
        var oversized = await Assert.ThrowsAsync<DocumentValidationException>(() =>
            storage.StageAsync(new MemoryStream([.. bytes, 0]), "image/png", "test.png", default));
        Assert.Equal("document.too_large", oversized.Code);
        Assert.Empty(db.ChangeTracker.Entries());
    }

    private sealed class RejectScanner : IDocumentScanner
    {
        public Task<bool> IsCleanAsync(ReadOnlyMemory<byte> content, CancellationToken ct) => Task.FromResult(false);
    }
}
