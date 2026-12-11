namespace Dentology.Infrastructure.Exceptions;

/// <summary>
/// Base of the expected errors. The API's exception handler turns each one into a ProblemDetails
/// response with its status code and <see cref="Code"/>; anything else is a 500.
/// </summary>
public abstract class DentologyException : Exception
{
    protected DentologyException(string code, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
    }

    /// <summary>Stable machine-readable code the client maps to a Spanish message.</summary>
    public string Code { get; }

    public abstract int StatusCode { get; }

    /// <summary>Extra fields for the ProblemDetails body.</summary>
    public virtual IReadOnlyDictionary<string, object?> Extensions { get; } = new Dictionary<string, object?>();
}

/// <summary>404. Also used for rows of another clinic, so their existence is not revealed.</summary>
public sealed class NotFoundException(string entityName, Guid id)
    : DentologyException("not_found", $"{entityName} {id} was not found.")
{
    public override int StatusCode => 404;
}

/// <summary>409: the request clashes with existing data (duplicate email, concurrent edit).</summary>
public sealed class ConflictException : DentologyException
{
    public ConflictException(string message, Exception? innerException = null)
        : base("conflict", message, innerException)
    {
    }

    public ConflictException(string code, string message)
        : base(code, message)
    {
    }

    public override int StatusCode => 409;
}

/// <summary>400: valid shape, but breaks a business rule.</summary>
public sealed class BusinessRuleException(string code, string message) : DentologyException(code, message)
{
    public override int StatusCode => 400;
}
