namespace UniWay.Application.Common.Models;

/// <summary>
/// Result type used by application services so controllers stay thin and do not
/// contain business logic or exception-to-status-code mapping.
/// </summary>
public class OperationResult
{
    public bool Succeeded { get; protected init; }

    public string? ErrorCode { get; protected init; }

    public string? ErrorMessage { get; protected init; }

    protected OperationResult()
    {
    }

    public static OperationResult Success() => new() { Succeeded = true };

    public static OperationResult Failure(string errorCode, string? errorMessage = null)
        => new()
        {
            Succeeded = false,
            ErrorCode = errorCode,
            ErrorMessage = errorMessage ?? errorCode
        };
}

public sealed class OperationResult<T> : OperationResult
{
    public T? Value { get; private init; }

    public static OperationResult<T> Success(T value)
        => new() { Succeeded = true, Value = value };

    public static new OperationResult<T> Failure(string errorCode, string? errorMessage = null)
        => new()
        {
            Succeeded = false,
            ErrorCode = errorCode,
            ErrorMessage = errorMessage ?? errorCode
        };
}
