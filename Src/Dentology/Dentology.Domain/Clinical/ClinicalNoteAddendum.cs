using Dentology.Domain.Core;

namespace Dentology.Domain.Clinical;

/// <summary>A correction or addition to a closed note. Never edited or removed; the author is CreatedBy.</summary>
public sealed class ClinicalNoteAddendum : BaseEntity, IAuditedEntity
{
    public const int TextMaxLength = 2000;

    private ClinicalNoteAddendum()
    {
    }

    internal ClinicalNoteAddendum(Guid clinicalNoteId, string text, DateTime addedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var trimmed = text.Trim();
        ArgumentOutOfRangeException.ThrowIfGreaterThan(trimmed.Length, TextMaxLength, nameof(text));
        ClinicalNoteId = clinicalNoteId;
        Text = trimmed;
        AddedAt = addedAt;
    }

    public Guid ClinicalNoteId { get; private set; }

    public string Text { get; private set; } = string.Empty;

    /// <summary>UTC.</summary>
    public DateTime AddedAt { get; private set; }
}
