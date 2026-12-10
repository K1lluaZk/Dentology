using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Dentology.Persistence.Conventions;

/// <summary>Stores <see cref="DateTime"/> values as-is and reads them back as UTC.</summary>
public sealed class UtcDateTimeConverter()
    : ValueConverter<DateTime, DateTime>(
        value => value,
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

/// <summary>Nullable version of <see cref="UtcDateTimeConverter"/>.</summary>
public sealed class NullableUtcDateTimeConverter()
    : ValueConverter<DateTime?, DateTime?>(
        value => value,
        value => value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : value);
