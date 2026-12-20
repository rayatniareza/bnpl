namespace RY.DocumentImages;

public sealed class ImageValidationException(string code) : Exception(code)
{
    public string Code { get; } = code;
}
