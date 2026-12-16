using Dentology.Contracts.Auth;

namespace Dentology.Client.Tests.Auth;

public class PermissionsTests
{
    [Fact]
    public void Admin_HoldsEveryPermission()
    {
        Assert.All(Permissions.All, permission => Assert.True(Permissions.IsGranted(Roles.Admin, permission), permission));
    }

    [Fact]
    public void All_ListsEveryPermissionOfTheMatrix_Once()
    {
        Assert.Equal(Permissions.RolesByPermission.Keys.Order(), Permissions.All.Order());
        Assert.Equal(Permissions.All.Count, Permissions.All.Distinct().Count());
    }

    [Fact]
    public void OtherRoles_KeepTheirLimits()
    {
        Assert.Equal([Roles.Admin, Roles.Dentist], Permissions.RolesByPermission[Permissions.ClinicalRecordsEdit]);
        Assert.False(Permissions.IsGranted(Roles.Receptionist, Permissions.PaymentsVoid));
        Assert.False(Permissions.IsGranted(Roles.Assistant, Permissions.Settings));
    }
}
