using RY.Customers.Application;
using RY.DocumentImages;

namespace RY.Customers.Infrastructure.Storage;

internal static class DocumentImage
{
    public static string Validate(byte[] bytes, string contentType, string fileName)
    {
        try
        {
            return DocumentImageValidator.Validate(bytes, contentType, fileName);
        }
        catch (ImageValidationException e)
        {
            throw new DocumentValidationException(e.Code);
        }
    }
}
