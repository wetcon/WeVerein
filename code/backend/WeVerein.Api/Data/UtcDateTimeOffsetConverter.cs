using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace WeVerein.Api.Data;

/// <summary>Wandelt Zeitpunkte verlustfrei in vergleichbare UTC-Ticks und zurück.</summary>
public sealed class UtcDateTimeOffsetConverter()
    : ValueConverter<DateTimeOffset, long>(
        value => value.UtcTicks,
        value => new DateTimeOffset(value, TimeSpan.Zero));
