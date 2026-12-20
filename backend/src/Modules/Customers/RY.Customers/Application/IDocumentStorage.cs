namespace RY.Customers.Application;

internal interface IDocumentStorage
{
    Task<StoredDocument> StageAsync(Stream stream, string contentType, string fileName, CancellationToken ct);
    Task<byte[]?> ReadAsync(Guid key, CancellationToken ct);
}

internal sealed record StoredDocument(Guid Key, string ContentType, int SizeBytes, string Sha256);

internal interface IDocumentScanner
{
    Task<bool> IsCleanAsync(ReadOnlyMemory<byte> content, CancellationToken ct);
}

internal sealed class DocumentValidationException(string code) : Exception(code)
{
    public string Code { get; } = code;
}
