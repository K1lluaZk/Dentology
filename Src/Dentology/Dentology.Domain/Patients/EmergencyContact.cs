namespace Dentology.Domain.Patients;

/// <summary>Who to call in an emergency. Stored with the patient (owned value).</summary>
public sealed record EmergencyContact(string Name, string? Relationship, string Phone);
