namespace RY.SharedKernel;

public enum ErrorKind { Validation, Domain, NotFound, Conflict, Unauthorized, Forbidden, Unavailable, Unexpected }

public sealed record Error(ErrorKind Kind, string Code);

public sealed class Result<T> where T : notnull
{
    private readonly T? value;
    public Error? Error { get; }
    public bool IsSuccess => Error is null;
    public T Value => IsSuccess ? value! : throw new InvalidOperationException("Failure has no value.");

    private Result(T? value, Error? error) => (this.value, Error) = (value, error);
    public static Result<T> Success(T value) => new(value ?? throw new ArgumentNullException(nameof(value)), null);
    public static Result<T> Failure(Error error) => new(default, error ?? throw new ArgumentNullException(nameof(error)));
}
