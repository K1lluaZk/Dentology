using Dentology.Domain.Core;

namespace Dentology.Domain.Scheduling;

/// <summary>
/// One status change of an appointment (work plan §9.3). Never updated. Who made it is the audit
/// <c>CreatedBy</c>; <see cref="FromStatus"/> is null for the booking itself.
/// </summary>
public sealed class AppointmentStatusHistory : BaseEntity
{
    public const int CommentMaxLength = 300;

    private AppointmentStatusHistory()
    {
    }

    internal AppointmentStatusHistory(Guid appointmentId, AppointmentStatus? fromStatus, AppointmentStatus toStatus, DateTime changedAt, string? comment)
    {
        if (changedAt.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamps must be in UTC.", nameof(changedAt));
        }

        var trimmed = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
        if (trimmed is not null)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(trimmed.Length, CommentMaxLength, nameof(comment));
        }

        AppointmentId = appointmentId;
        FromStatus = fromStatus;
        ToStatus = toStatus;
        ChangedAt = changedAt;
        Comment = trimmed;
    }

    public Guid AppointmentId { get; private set; }

    public AppointmentStatus? FromStatus { get; private set; }

    public AppointmentStatus ToStatus { get; private set; }

    public DateTime ChangedAt { get; private set; }

    /// <summary>The reason of a cancellation or no-show.</summary>
    public string? Comment { get; private set; }
}
