namespace RY.Customers.Application;

// Future outbound ports only. Manual review must never manufacture provider evidence.
internal sealed record VerificationEvidence(string Provider, string Reference, DateTimeOffset CheckedAt, bool Matched);

internal interface IMobileOwnershipVerification
{
    Task<VerificationEvidence> VerifyAsync(string mobile, string nationalId, CancellationToken ct);
}

internal interface INationalIdentityVerification
{
    Task<VerificationEvidence> VerifyAsync(string nationalId, DateOnly birthDate, CancellationToken ct);
}

internal interface IDocumentVerification
{
    Task<VerificationEvidence> VerifyAsync(Stream image, string nationalId, CancellationToken ct);
}

internal interface ILivenessVerification
{
    Task<VerificationEvidence> VerifyAsync(Stream capture, CancellationToken ct);
}

internal interface IDocumentTextRecognition
{
    Task<string> ExtractAsync(Stream image, CancellationToken ct);
}
