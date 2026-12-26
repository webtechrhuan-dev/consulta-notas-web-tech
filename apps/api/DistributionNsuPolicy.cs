namespace ConsultaNotas.Api;

public static class DistributionNsuPolicy
{
    public static bool IsValidNsu(string? value) =>
        value is { Length: 15 } && value.All(char.IsAsciiDigit);

    public static bool IsValidNsuPair(string? ultNsu, string? maxNsu) =>
        IsValidNsu(ultNsu) &&
        IsValidNsu(maxNsu) &&
        string.CompareOrdinal(ultNsu, maxNsu) <= 0;

    public static bool ShouldPersistNsu(string? status, string? ultNsu, string? maxNsu) =>
        status is "137" or "138" && IsValidNsuPair(ultNsu, maxNsu);

    public static bool RequiresOneHourCooldown(string? status, string? ultNsu, string? maxNsu) =>
        status is "137" or "656" ||
        (status == "138" && IsValidNsuPair(ultNsu, maxNsu) &&
         string.Equals(ultNsu, maxNsu, StringComparison.Ordinal));
}
