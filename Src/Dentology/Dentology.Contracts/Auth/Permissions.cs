namespace Dentology.Contracts.Auth;

/// <summary>
/// Actions of the permission matrix (work plan §12). The API registers one authorization
/// policy per permission; the client uses the same names to hide what a role cannot do.
/// </summary>
public static class Permissions
{
    public const string PatientsManage = "patients.manage";
    public const string MedicalAlertsAdd = "medical-alerts.add";
    public const string MedicalAlertsDeactivate = "medical-alerts.deactivate";
    public const string ScheduleManage = "schedule.manage";
    public const string AppointmentStatusChange = "appointments.status";
    public const string ClinicalRecordsView = "clinical.view";
    public const string ClinicalRecordsEdit = "clinical.edit";
    public const string TreatmentPlansView = "treatment-plans.view";
    public const string TreatmentPlansCreate = "treatment-plans.create";
    public const string QuotesPresent = "quotes.present";
    public const string ImagesUpload = "images.upload";
    public const string PaymentsRecord = "payments.record";
    public const string PaymentsVoid = "payments.void";
    public const string CashClosing = "cash.closing";
    public const string Inventory = "inventory";
    public const string Settings = "settings";
    public const string Reports = "reports";

    /// <summary>
    /// Roles that hold each permission. "Own only" and "read-only" limits are checked per endpoint.
    /// The admin holds every permission (owner decision, docs/decisions.md "Admin console"); the lists below name
    /// the other roles and <see cref="RolesByPermission"/> adds the admin to each.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> RolesByPermission =
        new Dictionary<string, IReadOnlyList<string>>
        {
            // Not in the §12 table: register and edit patients (anyone signed in can view them).
            [PatientsManage] = [Roles.Admin, Roles.Dentist, Roles.Receptionist],

            // Not in the §12 table: whoever hears about an allergy records it; only a dentist decides it no longer applies.
            // The anamnesis itself follows ClinicalRecordsView / ClinicalRecordsEdit.
            [MedicalAlertsAdd] = Roles.All,
            [MedicalAlertsDeactivate] = [Roles.Dentist],
            [ScheduleManage] = Roles.All,
            [AppointmentStatusChange] = Roles.All,
            [ClinicalRecordsView] = [Roles.Admin, Roles.Dentist, Roles.Assistant],
            [ClinicalRecordsEdit] = [Roles.Dentist],
            // Not in the §12 table: the front desk presents the quote, the assistant prepares the visit.
            [TreatmentPlansView] = Roles.All,
            [TreatmentPlansCreate] = [Roles.Dentist],
            [QuotesPresent] = [Roles.Admin, Roles.Dentist, Roles.Receptionist],
            [ImagesUpload] = [Roles.Admin, Roles.Dentist, Roles.Assistant],
            [PaymentsRecord] = [Roles.Admin, Roles.Receptionist],
            [PaymentsVoid] = [Roles.Admin],
            [CashClosing] = [Roles.Admin, Roles.Receptionist],
            [Inventory] = [Roles.Admin, Roles.Assistant],
            [Settings] = [Roles.Admin],
            [Reports] = [Roles.Admin, Roles.Dentist],
        }.ToDictionary(p => p.Key, p => (IReadOnlyList<string>)[Roles.Admin, .. p.Value.Where(r => r != Roles.Admin)]);

    /// <summary>Every permission, in the order of the matrix shown to the admin.</summary>
    public static readonly IReadOnlyList<string> All =
    [
        PatientsManage, MedicalAlertsAdd, MedicalAlertsDeactivate, ScheduleManage, AppointmentStatusChange,
        ClinicalRecordsView, ClinicalRecordsEdit, TreatmentPlansView, TreatmentPlansCreate, QuotesPresent,
        ImagesUpload, PaymentsRecord, PaymentsVoid, CashClosing, Inventory, Settings, Reports,
    ];

    public static bool IsGranted(string role, string permission)
        => RolesByPermission.TryGetValue(permission, out var roles) && roles.Contains(role);
}
