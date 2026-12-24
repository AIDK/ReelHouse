namespace Reelhouse.Domain.Settings;

/// <summary>
/// A named server setting. Keys are short identifiers; values are opaque text.
/// </summary>
public sealed class AppSetting
{
    public const int MaxKeyLength = 128;
    public const int MaxValueLength = 4000;

    // Parameterless constructor for EF Core materialisation.
    private AppSetting()
    {
        Key = string.Empty;
        Value = string.Empty;
    }

    private AppSetting(string key, string value, DateTime utcNow)
    {
        Key = key;
        Value = value;
        UpdatedUtc = utcNow;
    }

    public string Key { get; private set; }

    public string Value { get; private set; }

    public DateTime UpdatedUtc { get; private set; }

    public static AppSetting Create(string key, string value, DateTime utcNow)
    {
        ValidateKey(key);
        ValidateValue(value);
        ValidateUtc(utcNow);

        return new AppSetting(key, value, utcNow);
    }

    public void Update(string value, DateTime utcNow)
    {
        ValidateValue(value);
        ValidateUtc(utcNow);

        Value = value;
        UpdatedUtc = utcNow;
    }

    private static void ValidateKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("A setting key is required.", nameof(key));
        }

        if (key.Length > MaxKeyLength)
        {
            throw new ArgumentException($"A setting key cannot exceed {MaxKeyLength} characters.", nameof(key));
        }

        if (key.Any(char.IsWhiteSpace))
        {
            throw new ArgumentException("A setting key cannot contain whitespace.", nameof(key));
        }
    }

    private static void ValidateValue(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (value.Length > MaxValueLength)
        {
            throw new ArgumentException($"A setting value cannot exceed {MaxValueLength} characters.", nameof(value));
        }
    }

    private static void ValidateUtc(DateTime utcNow)
    {
        if (utcNow.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamps must be UTC.", nameof(utcNow));
        }
    }
}
