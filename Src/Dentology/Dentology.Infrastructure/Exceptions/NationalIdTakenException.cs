namespace Dentology.Infrastructure.Exceptions;

/// <summary>409: another patient of the clinic has this cédula. Points at that patient so the UI can open it.</summary>
public sealed class NationalIdTakenException : DentologyException
{
    public NationalIdTakenException(Guid existingPatientId, string existingRecordNumber)
        : base("national_id_taken", "Another patient already has this cédula.")
    {
        Extensions = new Dictionary<string, object?>
        {
            ["existingPatientId"] = existingPatientId,
            ["existingRecordNumber"] = existingRecordNumber,
        };
    }

    public override int StatusCode => 409;

    public override IReadOnlyDictionary<string, object?> Extensions { get; }
}
