namespace Dentology.Contracts.Dtos.Patients;

/// <summary>Patient fields a spreadsheet column can fill (<see cref="ImportColumnDto.Field"/>).</summary>
public static class PatientImportFields
{
    /// <summary>"Nombre completo": split into first name (first word) and last name (the rest).</summary>
    public const string FullName = "FullName";
    public const string FirstName = "FirstName";
    public const string LastName = "LastName";
    public const string NationalId = "NationalId";
    public const string BirthDate = "BirthDate";
    public const string Sex = "Sex";
    public const string Phone = "Phone";
    public const string Email = "Email";
    public const string Address = "Address";
    public const string EmergencyContactName = "EmergencyContactName";
    public const string EmergencyContactRelationship = "EmergencyContactRelationship";
    public const string EmergencyContactPhone = "EmergencyContactPhone";

    /// <summary>The insurer's name, matched against the clinic's insurers.</summary>
    public const string Insurance = "Insurance";
    public const string PolicyNumber = "PolicyNumber";
}

/// <summary>What happens to an imported row.</summary>
public static class ImportRowStatus
{
    public const string Ready = "Ready";
    public const string Error = "Error";

    /// <summary>The patient already exists (same cédula, or same name and phone): the row is skipped.</summary>
    public const string Duplicate = "Duplicate";
}

/// <summary>Why a row cannot be imported, besides the patient form's codes (<see cref="PatientErrorCodes"/>).</summary>
public static class ImportRowErrors
{
    public const string MissingName = "missing_name";
    public const string InvalidEmail = "invalid_email";
    public const string TooLong = "too_long";
    public const string UnknownInsurance = "unknown_insurance";
    public const string DuplicateInFile = "duplicate_in_file";
}

/// <summary>A header of the file and the patient field it fills; <c>Field</c> null = the column is ignored.</summary>
public sealed record ImportColumnDto(string Header, string? Field);

/// <summary>One row as it would be imported. <c>Line</c> is the spreadsheet line (1 = headers).</summary>
public sealed record ImportRowDto(
    int Line,
    string FullName,
    string? NationalId,
    string? Phone,
    DateOnly? BirthDate,
    string? Insurance,
    string Status,
    IReadOnlyList<string> Errors,
    string? ExistingRecordNumber);

/// <summary>The check of a file before importing it: how each column is read and what happens to each row.</summary>
public sealed record PatientImportPreviewDto(
    string FileName,
    IReadOnlyList<ImportColumnDto> Columns,
    int ReadyCount,
    int ErrorCount,
    int DuplicateCount,
    IReadOnlyList<ImportRowDto> Rows);

/// <summary>The import's outcome: the ready rows became patients with consecutive record numbers.</summary>
public sealed record PatientImportResultDto(int Created, int Skipped, string? FirstRecordNumber, string? LastRecordNumber);

/// <summary>ProblemDetails codes of a file that cannot be imported at all.</summary>
public static class PatientImportErrorCodes
{
    public const string UnsupportedFile = "import_unsupported_file";
    public const string UnreadableFile = "import_unreadable_file";
    public const string EmptyFile = "import_empty_file";
    public const string TooManyRows = "import_too_many_rows";
    public const string FileTooLarge = "import_file_too_large";
    public const string MissingColumns = "import_missing_columns";
}

public static class PatientImportLimits
{
    public const int MaxRows = 5000;

    /// <summary>5 MB.</summary>
    public const long MaxFileBytes = 5 * 1024 * 1024;
}
