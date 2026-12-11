using Dentology.Contracts.Dtos.Patients;
using Dentology.Domain.Patients;

namespace Dentology.Application.Patients;

internal static class MedicalRecordMappings
{
    public static MedicalHistoryDto ToDto(this MedicalHistory history, IReadOnlyDictionary<Guid, string> names) => new(
        history.Id,
        history.Version,
        history.Diseases,
        history.Medications,
        history.Allergies,
        history.Surgeries,
        history.IsPregnant,
        history.Habits,
        history.Notes,
        history.CreatedAt,
        NameOf(history.CreatedBy, names));

    public static MedicalAlertDto ToDto(this MedicalAlert alert, IReadOnlyDictionary<Guid, string> names) => new(
        alert.Id,
        alert.Description,
        alert.Severity.ToString(),
        alert.IsActive,
        alert.CreatedAt,
        NameOf(alert.CreatedBy, names),
        alert.DeactivatedAt,
        NameOf(alert.DeactivatedBy, names),
        alert.DeactivationReason);

    private static string? NameOf(string? userId, IReadOnlyDictionary<Guid, string> names)
        => Guid.TryParse(userId, out var id) && names.TryGetValue(id, out var name) ? name : null;
}
