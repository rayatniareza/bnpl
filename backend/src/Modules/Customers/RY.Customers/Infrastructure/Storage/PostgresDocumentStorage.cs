using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using RY.Customers.Application;
using RY.Customers.Domain;

namespace RY.Customers.Infrastructure.Storage;

internal sealed class PostgresDocumentStorage(CustomersDbContext db, IConfiguration configuration,
    IEnumerable<IDocumentScanner> scanners) : IDocumentStorage
{
    private sealed class DocumentObject
    {
        public Guid Id { get; init; } = Guid.NewGuid();
        public required byte[] Content { get; init; }
    }

    internal static void Configure(ModelBuilder builder)
    {
        var objects = builder.Entity<DocumentObject>();
        objects.ToTable("document_objects", CustomersModule.Schema);
        objects.Property(o => o.Id).HasColumnName("id").ValueGeneratedNever();
        objects.Property(o => o.Content).HasColumnName("content").HasColumnType("bytea");
        builder.Entity<CustomerDocument>().HasOne<DocumentObject>().WithMany()
            .HasForeignKey(d => d.StorageKey).OnDelete(DeleteBehavior.Restrict);
    }

    public async Task<StoredDocument> StageAsync(Stream stream, string contentType, string fileName, CancellationToken ct)
    {
        var maxBytes = configuration.GetValue("Documents:MaxBytes", 5 * 1024 * 1024);
        if (maxBytes is <= 0 or > 20 * 1024 * 1024)
            throw new InvalidOperationException("Documents:MaxBytes must be between 1 and 20971520.");

        var bytes = await ReadBoundedAsync(stream, maxBytes, ct);
        var detected = DocumentImage.Validate(bytes, contentType, fileName);
        foreach (var scanner in scanners)
            if (!await scanner.IsCleanAsync(bytes, ct))
                throw new DocumentValidationException("document.invalid_image");

        ct.ThrowIfCancellationRequested();
        var obj = new DocumentObject { Content = bytes };
        db.Add(obj); // Metadata and content must be saved together by the owning workflow.
        return new StoredDocument(obj.Id, detected, bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    public Task<byte[]?> ReadAsync(Guid key, CancellationToken ct) =>
        db.Set<DocumentObject>().AsNoTracking().Where(o => o.Id == key).Select(o => o.Content).SingleOrDefaultAsync(ct);

    private static async Task<byte[]> ReadBoundedAsync(Stream stream, int limit, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[64 * 1024];
        while (true)
        {
            var remaining = limit - (int)buffer.Length;
            var read = await stream.ReadAsync(chunk.AsMemory(0, Math.Min(chunk.Length, remaining + 1)), ct);
            if (read == 0) return buffer.ToArray();
            if (read > remaining) throw new DocumentValidationException("document.too_large");
            buffer.Write(chunk, 0, read);
        }
    }
}
