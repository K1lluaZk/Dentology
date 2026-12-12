namespace Dentology.Infrastructure.Exceptions;

/// <summary>409: the slot is taken or blocked. <c>conflictWithId</c> names the appointment or block in the way.</summary>
public sealed class SchedulingConflictException : DentologyException
{
    public SchedulingConflictException(string code, Guid? conflictWithId)
        : base(code, $"The slot is not available ({code}).")
    {
        Extensions = new Dictionary<string, object?> { ["conflictWithId"] = conflictWithId };
    }

    public override int StatusCode => 409;

    public override IReadOnlyDictionary<string, object?> Extensions { get; }
}
