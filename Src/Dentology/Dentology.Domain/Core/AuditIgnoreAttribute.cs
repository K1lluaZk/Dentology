namespace Dentology.Domain.Core;

/// <summary>
/// Leaves a property out of the audit log: secrets (password hashes) and noisy counters.
/// A change that touches only ignored properties writes no audit entry.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class AuditIgnoreAttribute : Attribute;
