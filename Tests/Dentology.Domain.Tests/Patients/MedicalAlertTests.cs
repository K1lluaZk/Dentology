using Dentology.Domain.Patients;

namespace Dentology.Domain.Tests.Patients;

public class MedicalAlertTests
{
    private static readonly DateTime Now = new(2026, 12, 11, 15, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void New_IsActive_WithTrimmedDescription()
    {
        var alert = new MedicalAlert(Guid.NewGuid(), " Alergia a la penicilina ", AlertSeverity.Severe);

        Assert.True(alert.IsActive);
        Assert.Equal("Alergia a la penicilina", alert.Description);
        Assert.Equal(AlertSeverity.Severe, alert.Severity);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void New_NeedsADescription(string description)
        => Assert.ThrowsAny<ArgumentException>(() => new MedicalAlert(Guid.NewGuid(), description, AlertSeverity.Caution));

    [Fact]
    public void New_RejectsUnknownSeverity()
        => Assert.Throws<ArgumentOutOfRangeException>(() => new MedicalAlert(Guid.NewGuid(), "Alergia", (AlertSeverity)7));

    [Fact]
    public void Deactivate_KeepsWhoWhenAndWhy()
    {
        var alert = new MedicalAlert(Guid.NewGuid(), "Anticoagulantes", AlertSeverity.Caution);
        var userId = Guid.NewGuid();

        alert.Deactivate(" Suspendió la warfarina ", userId, Now);

        Assert.False(alert.IsActive);
        Assert.Equal(Now, alert.DeactivatedAt);
        Assert.Equal(userId.ToString(), alert.DeactivatedBy);
        Assert.Equal("Suspendió la warfarina", alert.DeactivationReason);
    }

    [Fact]
    public void Deactivate_NeedsAReason()
    {
        var alert = new MedicalAlert(Guid.NewGuid(), "Anticoagulantes", AlertSeverity.Caution);

        Assert.ThrowsAny<ArgumentException>(() => alert.Deactivate(" ", null, Now));
        Assert.True(alert.IsActive);
    }

    [Fact]
    public void Deactivate_Twice_Fails()
    {
        var alert = new MedicalAlert(Guid.NewGuid(), "Anticoagulantes", AlertSeverity.Caution);
        alert.Deactivate("Ya no aplica", null, Now);

        Assert.Throws<InvalidOperationException>(() => alert.Deactivate("Otra vez", null, Now));
    }
}
