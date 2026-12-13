using System.Globalization;
using Dentology.Contracts.Dtos.Patients;
using Dentology.Domain.Patients;

namespace Dentology.Application.Patients;

/// <summary>
/// Reads a patient spreadsheet's headers and cells the way clinics write them in Spanish (or English):
/// "Cédula", "Teléfono", "Fecha de nacimiento", "ARS"… Accents, case, spaces and punctuation are ignored.
/// </summary>
internal static class PatientImportColumns
{
    private static readonly Dictionary<string, string> FieldByHeader = Build(new()
    {
        [PatientImportFields.FullName] = ["NOMBRECOMPLETO", "PACIENTE", "NOMBREDELPACIENTE", "NOMBREYAPELLIDO", "NOMBREYAPELLIDOS", "NOMBRESYAPELLIDOS", "FULLNAME"],
        [PatientImportFields.FirstName] = ["NOMBRE", "NOMBRES", "PRIMERNOMBRE", "FIRSTNAME"],
        [PatientImportFields.LastName] = ["APELLIDO", "APELLIDOS", "LASTNAME"],
        [PatientImportFields.NationalId] = ["CEDULA", "NOCEDULA", "NUMERODECEDULA", "NUMEROCEDULA", "DOCUMENTO", "IDENTIFICACION", "NATIONALID"],
        [PatientImportFields.BirthDate] = ["FECHADENACIMIENTO", "FECHANACIMIENTO", "NACIMIENTO", "FECHANAC", "FNACIMIENTO", "BIRTHDATE", "DATEOFBIRTH"],
        [PatientImportFields.Sex] = ["SEXO", "GENERO", "SEX", "GENDER"],
        [PatientImportFields.Phone] = ["TELEFONO", "CELULAR", "MOVIL", "TEL", "TELEFONOCELULAR", "WHATSAPP", "PHONE"],
        [PatientImportFields.Email] = ["CORREO", "CORREOELECTRONICO", "EMAIL"],
        [PatientImportFields.Address] = ["DIRECCION", "DOMICILIO", "ADDRESS"],
        [PatientImportFields.EmergencyContactName] = ["CONTACTODEEMERGENCIA", "CONTACTOEMERGENCIA", "EMERGENCIA"],
        [PatientImportFields.EmergencyContactRelationship] = ["PARENTESCO", "RELACION"],
        [PatientImportFields.EmergencyContactPhone] = ["TELEFONODEEMERGENCIA", "TELEFONOEMERGENCIA", "TELEMERGENCIA"],
        [PatientImportFields.Insurance] = ["ARS", "SEGURO", "SEGUROMEDICO", "ASEGURADORA", "INSURANCE"],
        [PatientImportFields.PolicyNumber] = ["POLIZA", "NOPOLIZA", "NUMERODEPOLIZA", "NSS", "AFILIADO", "NOAFILIADO", "NUMERODEAFILIADO"],
    });

    private static readonly string[] DateFormats =
    [
        "yyyy-MM-dd", "yyyy/MM/dd", "d/M/yyyy", "d-M-yyyy", "d.M.yyyy", "d/M/yy", "yyyy-MM-dd HH:mm:ss", "d/M/yyyy H:mm:ss",
    ];

    private static readonly string[] NoInsurance = ["PRIVADO", "NINGUNO", "NINGUNA", "NO", "NA", "SINSEGURO"];

    private static Dictionary<string, string> Build(Dictionary<string, string[]> aliases)
        => aliases.SelectMany(a => a.Value.Select(h => (Header: h, Field: a.Key))).ToDictionary(x => x.Header, x => x.Field);

    /// <summary>"Fecha de Nacimiento:" → "FECHADENACIMIENTO".</summary>
    public static string Key(string text) => new([.. SearchText.Normalize(text).Where(char.IsLetterOrDigit)]);

    /// <summary>The field each header fills; a field taken by an earlier column is not filled twice.</summary>
    public static IReadOnlyList<ImportColumnDto> Match(IReadOnlyList<string> headers)
    {
        var taken = new HashSet<string>();
        return [.. headers.Select(header =>
        {
            var field = FieldByHeader.GetValueOrDefault(Key(header));
            return new ImportColumnDto(header, field is not null && taken.Add(field) ? field : null);
        })];
    }

    /// <summary>A cédula Excel turned into a number loses its leading zeros ("1234567890" → "01234567890").</summary>
    public static string? NationalId(string? text)
    {
        var value = Clean(text);
        return value is { Length: 9 or 10 } && value.All(char.IsAsciiDigit) ? value.PadLeft(Domain.Patients.NationalId.Length, '0') : value;
    }

    /// <summary>The date, or false when the text is not a date. Empty text is no date (true, null).</summary>
    public static bool TryDate(string? text, out DateOnly? date)
    {
        date = null;
        var value = Clean(text);
        if (value is null)
        {
            return true;
        }

        if (DateTime.TryParseExact(value, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            date = DateOnly.FromDateTime(parsed);
            return true;
        }

        // An Excel date kept as its serial number (e.g. 33604 = 1 Jan 1992).
        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var serial) && serial is > 1 and < 80_000)
        {
            date = DateOnly.FromDateTime(DateTime.FromOADate(serial));
            return true;
        }

        return false;
    }

    /// <summary>"F", "Femenino", "Mujer" → Female; "M", "Masculino", "Hombre" → Male; anything else is kept to be refused.</summary>
    public static string? Sex(string? text) => Clean(text) is not { } value
        ? null
        : Key(value) switch
        {
            "F" or "FEMENINO" or "FEMENINA" or "MUJER" or "FEMALE" => nameof(Domain.Patients.Sex.Female),
            "M" or "MASCULINO" or "HOMBRE" or "MALE" => nameof(Domain.Patients.Sex.Male),
            _ => value,
        };

    /// <summary>True when the cell means "no insurance" ("Privado", "Ninguno", "N/A", empty).</summary>
    public static bool IsNoInsurance(string? text) => Clean(text) is not { } value || NoInsurance.Contains(Key(value));

    /// <summary>Trimmed text with single spaces, or null when blank.</summary>
    public static string? Clean(string? text)
        => string.IsNullOrWhiteSpace(text) ? null : string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
