namespace Dentology.Infrastructure.Exceptions;

/// <summary>403 with a code: the action is allowed for the role but not on this record (a dentist and someone else's appointment).</summary>
public sealed class ForbiddenException(string code, string message) : DentologyException(code, message)
{
    public override int StatusCode => 403;
}
