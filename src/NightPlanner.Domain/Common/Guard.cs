namespace NightPlanner.Domain.Common;

internal static class Guard
{
    public static DateTime UtcMinute(DateTime value, string name)
    {
        if (value.Kind != DateTimeKind.Utc)
            throw new DomainException($"{name} must be UTC.");
        if (value.Ticks % TimeSpan.TicksPerMinute != 0)
            throw new DomainException($"{name} must have minute precision.");
        return value;
    }

    public static int Positive(int value, string name) =>
        value > 0 ? value : throw new DomainException($"{name} must be positive, was {value}.");

    public static double Positive(double value, string name) =>
        value > 0 && double.IsFinite(value) ? value : throw new DomainException($"{name} must be positive, was {value}.");

    public static int InRange(int value, int min, int max, string name) =>
        value >= min && value <= max ? value : throw new DomainException($"{name} must be in [{min}, {max}], was {value}.");

    public static int NonNegative(int value, string name) =>
        value >= 0 ? value : throw new DomainException($"{name} must not be negative, was {value}.");

    public static double InRange(double value, double min, double max, string name) =>
        value >= min && value <= max && !double.IsNaN(value)
            ? value
            : throw new DomainException($"{name} must be in [{min}, {max}], was {value}.");

    public static string NotBlank(string? value, string name) =>
        string.IsNullOrWhiteSpace(value) ? throw new DomainException($"{name} must not be empty.") : value.Trim();

    public static TEnum Defined<TEnum>(TEnum value, string name) where TEnum : struct, Enum =>
        Enum.IsDefined(value) ? value : throw new DomainException($"{name} has unknown value {value}.");
}
