namespace TuneUp.Application.Common;

public enum ErrorType
{
    Validation,
    Unauthorized,
    NotFound,
    Conflict,

    /// <summary>A dependency (e.g. an external service or its configuration) isn't available right now.</summary>
    Unavailable,
}

public sealed record Error(ErrorType Type, string Code, string Message);

/// <summary>
/// Outcome of an operation that can fail for an expected business reason (wrong password, duplicate email...).
/// Expected failures are returned, not thrown; exceptions are kept for truly unexpected problems.
/// </summary>
public sealed class Result<T>
{
    private readonly T? _value;

    private Result(T value)
    {
        _value = value;
        IsSuccess = true;
    }

    private Result(Error error)
    {
        Error = error;
        IsSuccess = false;
    }

    public bool IsSuccess { get; }
    public Error? Error { get; }

    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException("Cannot read the value of a failed result.");

    public static Result<T> Success(T value) => new(value);
    public static Result<T> Failure(Error error) => new(error);

    public static implicit operator Result<T>(T value) => Success(value);
    public static implicit operator Result<T>(Error error) => Failure(error);
}
