namespace TicketGate.Application.Abstractions;

/// <summary>What kind of expected failure a <see cref="Failure"/> is; the API maps each to an HTTP status.</summary>
public enum FailureKind
{
    Validation,
    Unauthorized,
    NotFound,
    Conflict,

    /// <summary>The request is well formed, but the thing it acts on is not ready for it (422).</summary>
    Unprocessable,
    Locked,

    /// <summary>Something the use case depends on (e.g. the Pix provider) is down; trying later may work (503).</summary>
    Unavailable,
}

/// <summary>
/// An expected failure of a use case, typed so callers can react to it (unexpected ones are exceptions).
/// <see cref="Field"/> names the input at fault, for validation failures.
/// </summary>
public sealed record Failure(FailureKind Kind, string Code, string Message, string? Field = null)
{
    /// <summary>What the caller needs to react, e.g. the stock left; the API adds it to the problem.</summary>
    public IReadOnlyDictionary<string, object?> Data { get; init; } = new Dictionary<string, object?>();
}

/// <summary>The outcome of a use case that returns nothing on success.</summary>
public class Result
{
    protected Result(Failure? failure) => Failure = failure;

    public Failure? Failure { get; }

    public bool IsSuccess => Failure is null;

    public static Result Success() => new(null);

    public static Result Fail(Failure failure) => new(failure);
}

/// <summary>The outcome of a use case: a value, or an expected failure. Built by implicit conversion.</summary>
public sealed class Result<T> : Result
{
    private readonly T? _value;

    private Result(T value)
        : base(null) => _value = value;

    private Result(Failure failure)
        : base(failure)
    {
    }

    public T Value => IsSuccess ? _value! : throw new InvalidOperationException("A failed result has no value.");

    public static implicit operator Result<T>(T value) => new(value);

    public static implicit operator Result<T>(Failure failure) => new(failure);
}
