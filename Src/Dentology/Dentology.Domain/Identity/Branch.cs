using Dentology.Domain.Core;

namespace Dentology.Domain.Identity;

/// <summary>Sucursal: a physical location of a clinic (decision D2).</summary>
public sealed class Branch : BaseEntity, IAuditedEntity
{
    public const string DefaultTimeZoneId = "America/Santo_Domingo";

    private Branch()
    {
    }

    public Branch(string name, string? address = null, string? phone = null, string timeZoneId = DefaultTimeZoneId)
    {
        Update(name, address, phone, timeZoneId);
    }

    public string Name { get; private set; } = string.Empty;

    public string? Address { get; private set; }

    public string? Phone { get; private set; }

    /// <summary>IANA time zone used to show the branch's dates (stored in UTC).</summary>
    public string TimeZoneId { get; private set; } = DefaultTimeZoneId;

    public void Update(string name, string? address, string? phone, string timeZoneId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(timeZoneId);
        Name = name.Trim();
        Address = string.IsNullOrWhiteSpace(address) ? null : address.Trim();
        Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
        TimeZoneId = timeZoneId.Trim();
    }
}
