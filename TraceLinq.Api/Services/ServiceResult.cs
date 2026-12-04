namespace TraceLinq.Api.Services;

public enum ErrorKind { None, Invalid, NotFound, Conflict }

/// <summary>
/// What a service returns: a value, or an error the controller turns into an HTTP response.
/// Keeps HTTP out of the services so they can be tested directly.
/// </summary>
public class ServiceResult<T>
{
    public T? Value { get; private init; }
    public ErrorKind Kind { get; private init; }
    public string? Error { get; private init; }

    /// <summary>The request field the error is about, when there is one.</summary>
    public string? Field { get; private init; }

    public bool IsSuccess => Kind == ErrorKind.None;

    public static ServiceResult<T> Ok(T value) => new() { Value = value };

    public static ServiceResult<T> Fail(ErrorKind kind, string error, string? field = null) =>
        new() { Kind = kind, Error = error, Field = field };
}
