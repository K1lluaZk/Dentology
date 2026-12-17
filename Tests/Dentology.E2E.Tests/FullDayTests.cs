using System.Globalization;
using System.Net.Http.Json;
using Dentology.Contracts.Dtos.Billing;
using Dentology.Contracts.Dtos.Clinics;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Contracts.Dtos.Scheduling;

namespace Dentology.E2E.Tests;

/// <summary>
/// Milestone 1's acceptance flow, through the screens: the receptionist books a visit, registers the arrival
/// and sends the patient to the chair; the dentist writes and closes the clinical note; the receptionist
/// collects the payment (PDF receipt) and closes the cash shift, which balances.
/// </summary>
public sealed class FullDayTests(DentologyApp app) : IClassFixture<DentologyApp>, IDisposable
{
    private const string Receptionist = "recepcion@dentology.local";
    private const string Dentist = "dentista@dentology.local";
    private const string Admin = "admin@dentology.local";
    private const decimal OpeningFloat = 1000m;

    private readonly string _downloads = Directory.CreateTempSubdirectory("dentology-e2e-").FullName;
    private readonly List<Browser> _browsers = [];

    public void Dispose()
    {
        // The last screen of each browser, to see where a failed run stopped (CI uploads E2E_ARTIFACTS).
        var artifacts = Environment.GetEnvironmentVariable("E2E_ARTIFACTS");
        for (var i = 0; i < _browsers.Count; i++)
        {
            if (artifacts is not null)
            {
                Directory.CreateDirectory(artifacts);
                _browsers[i].Screenshot(Path.Combine(artifacts, $"{nameof(FullDayTests)}-browser{i + 1}.png"));
            }

            _browsers[i].Dispose();
        }

        Directory.Delete(_downloads, recursive: true);
    }

    private Browser Open()
    {
        var browser = new Browser(app.App, _downloads);
        _browsers.Add(browser);
        return browser;
    }

    [Fact]
    public async Task AVisit_FromBooking_ToTheCashClosing()
    {
        // Setup through the API: a chair of its own, the dentist working all day, a new patient.
        var run = DateTime.UtcNow.ToString("HHmmssfff", CultureInfo.InvariantCulture);
        using var admin = await app.SignedInAsync(Admin);
        using var reception = await app.SignedInAsync(Receptionist);
        (await admin.PutAsJsonAsync("api/clinic", new UpdateClinicRequest
        {
            Name = "Clínica E2E",
            TaxId = "101000001",
        })).EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync("api/fiscal-sequences", new AddFiscalSequenceRequest
        {
            Type = FiscalReceiptTypeNames.Consumo,
            From = 1,
            To = 100,
            ExpiresOn = DateOnly.FromDateTime(DateTime.UtcNow).AddYears(1),
        })).EnsureSuccessStatusCode();
        var dentist = (await admin.GetFromJsonAsync<List<DentistDto>>("api/dentists"))!.First(d => d.FullName.Contains("Carlos", StringComparison.Ordinal));
        var register = (await reception.GetFromJsonAsync<CashRegisterDto>("api/cash-register"))!;
        var branchId = register.BranchId;
        (await admin.PutAsJsonAsync($"api/dentists/{dentist.Id}/working-periods", new SaveWorkingPeriodsRequest
        {
            Periods = [.. Enum.GetValues<DayOfWeek>().Select(d => new WorkingPeriodDto(branchId, d, new TimeOnly(0, 0), new TimeOnly(23, 59)))],
        })).EnsureSuccessStatusCode();
        var chair = $"Sillón E2E {run}";
        (await admin.PostAsJsonAsync("api/chairs", new SaveChairRequest { BranchId = branchId, Name = chair })).EnsureSuccessStatusCode();
        var patientName = $"Prueba{run}";
        var patient = (await (await reception.PostAsJsonAsync("api/patients", new SavePatientRequest
        {
            FirstName = patientName,
            LastName = "Extremo",
            Phone = $"809{run[..7]}",
        })).Content.ReadFromJsonAsync<PatientDto>())!;
        var now = register.Now;
        var start = now.AddMinutes(10 - (now.Minute % 5));
        Assert.True(start.Date == now.Date, "The flow books today: run it before 23:45 branch time.");

        // 1. Agenda: the receptionist books the visit.
        var desk = Open();
        desk.SignIn(Receptionist, app.Password, "agenda");
        desk.Click("button", "+ Nueva cita");
        desk.Type(".panel-form input[type=search]", patientName);
        desk.Click(".patient-results button", patientName);
        desk.Pick(".panel-form select", dentist.FullName);
        desk.Pick(".panel-form select", chair);
        desk.Pick(".panel-form input[type=time]", start.ToString("HH:mm", CultureInfo.InvariantCulture));
        desk.Type(".panel-form input[maxlength='200']", "Molestia al masticar");
        desk.Click(".panel-form button[type=submit]");
        desk.Find(".slot.appointment", patientName);

        // 2. Waiting room: arrival, then to the chair.
        desk.Go("sala-de-espera");
        desk.Click(".tab", "Próximas citas");
        desk.Find(".room-table tbody tr", patientName).FindElement(OpenQA.Selenium.By.CssSelector(".row-action button")).Click();
        desk.Click(".tab", "En sala de espera");
        desk.Find(".room-table tbody tr", patientName).FindElement(OpenQA.Selenium.By.CssSelector(".row-action .btn-primary")).Click();
        desk.Click(".tab", "En atención");
        desk.Find(".room-table tbody tr", patientName);

        // 3. The dentist writes the note, adds the resin and closes it.
        var chairside = Open();
        chairside.SignIn(Dentist, app.Password, "atencion");
        chairside.Find(".treatment-list tbody tr", patientName).FindElement(OpenQA.Selenium.By.CssSelector(".row-action a")).Click();
        chairside.TypeEach(
            ".note-card textarea",
            "Molestia al masticar en el sector posterior inferior derecho.",
            "Lesión cariosa oclusal en 46.",
            "Se realizó restauración con resina compuesta en 46.");
        chairside.Click("button", "+ Agregar procedimiento");
        chairside.Pick(".add-line select", "RES-01");
        chairside.Type(".add-line input.short", "46");
        chairside.Click(".surface", "Oclusal"); // the demo catalog charges resin per surface
        chairside.Click(".add-line button[type=submit]");
        chairside.Find(".lines tbody tr", "46 · O");
        chairside.Click("button", "Guardar borrador");
        chairside.Find(".alert-success");
        chairside.Click("button", "Cerrar nota");
        chairside.Click(".confirm .btn-primary", "Sí, cerrar nota");
        chairside.Find(".alert-success", "Por cobrar");

        // 4. Caja: the receptionist opens the shift and collects the whole balance in cash.
        desk.Go("caja");
        desk.Type(".open-form input", OpeningFloat.ToString(CultureInfo.InvariantCulture));
        desk.Click(".open-form button");
        desk.Find(".kpi");
        desk.Find("section[aria-label='Por cobrar'] tbody tr", patientName).FindElement(OpenQA.Selenium.By.CssSelector(".row-action a")).Click();
        var amount = decimal.Parse(desk.WaitFor(() => desk.Find(".payment-form input").GetDomProperty("value") is { Length: > 0 } v ? v : null, "amount"), CultureInfo.InvariantCulture);
        Assert.True(amount > 0);
        desk.Click("input.with-invoice");
        desk.Find(".fiscal-fields");
        desk.Click(".form-buttons .btn-primary", "Registrar pago");
        var paid = desk.Text(".payment-done h2");
        Assert.StartsWith("Pago registrado · RC-", paid, StringComparison.Ordinal);
        desk.Find(".payment-done .done-ncf", "B0200000001");
        var receipt = $"recibo-{paid.Split("· ")[1].Trim()}.pdf";
        desk.WaitUntil(() => File.Exists(Path.Combine(_downloads, receipt)), "the PDF receipt download");
        Assert.StartsWith("%PDF", await File.ReadAllTextAsync(Path.Combine(_downloads, receipt)), StringComparison.Ordinal);
        var invoice = "factura-B0200000001.pdf";
        desk.WaitUntil(() => File.Exists(Path.Combine(_downloads, invoice)), "the PDF invoice download");
        Assert.StartsWith("%PDF", await File.ReadAllTextAsync(Path.Combine(_downloads, invoice)), StringComparison.Ordinal);

        // 5. Cierre de caja: the counted cash matches; the shift closes.
        desk.Go("caja/cierre");
        desk.Type(".count-card input", (OpeningFloat + amount).ToString(CultureInfo.InvariantCulture));
        Assert.Equal("✓ La caja cuadra", desk.Text(".kpi-hint.balanced"));
        desk.Click("button", "Confirmar cierre");
        desk.Find(".alert-success", "Turno cerrado");

        // What the screens did, as the API sees it.
        var account = (await reception.GetFromJsonAsync<PatientAccountDto>($"api/patients/{patient.Id}/account"))!;
        Assert.Equal(0m, account.Balance);
        var issuedInvoice = Assert.Single(account.Invoices);
        Assert.Equal(("B0200000001", "Issued", amount), (issuedInvoice.Ncf, issuedInvoice.Status, issuedInvoice.Total));
        var visit = Assert.Single(account.Charges);
        Assert.Equal(("RES-01", 46, "O", amount), (visit.Code, visit.Tooth, visit.Surfaces, visit.Amount));
        Assert.Equal("B0200000001", visit.InvoiceNcf);
        var appointment = (await reception.GetFromJsonAsync<AppointmentDto>($"api/appointments/{visit.AppointmentId}"))!;
        Assert.Equal("Completed", appointment.Status);
        var closed = (await reception.GetFromJsonAsync<CashRegisterDto>($"api/cash-register?branchId={branchId}"))!.LastClosed!;
        Assert.Equal((0m, OpeningFloat + amount), (closed.Difference, closed.ExpectedCash));
        Assert.Equal((1, amount), (closed.InvoiceCount, closed.InvoiceTotal));
        var severeLogs = desk.SevereLogs().Concat(chairside.SevereLogs()).ToList();
        Assert.True(severeLogs.Count == 0, string.Join(Environment.NewLine, severeLogs));
    }
}
