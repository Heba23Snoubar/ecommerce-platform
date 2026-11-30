namespace Shared.Correlation;

public static class CorrelationIdContext
{
    private static readonly AsyncLocal<string?> CurrentId = new();

    public static string? Current
    {
        get => CurrentId.Value;
        set => CurrentId.Value = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
