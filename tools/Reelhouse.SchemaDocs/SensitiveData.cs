namespace Reelhouse.SchemaDocs;

/// <summary>Decides which sample values must never be written out.</summary>
public static class SensitiveData
{
    public const string Mask = "••• hidden •••";

    private static readonly string[] SecretWords = ["password", "stamp", "token", "secret", "apikey"];

    private static readonly (string Table, string Column)[] SecretColumns =
    [
        ("AspNetUserTokens", "Value"),
        ("AspNetUserLogins", "ProviderKey"),
        ("AspNetUserClaims", "ClaimValue"),
        ("AspNetRoleClaims", "ClaimValue"),
        ("AspNetUsers", "PhoneNumber"),
    ];

    public static bool IsSecretColumn(string table, string column) =>
        ContainsSecretWord(column)
        || SecretColumns.Any(c => c.Table.Equals(table, StringComparison.OrdinalIgnoreCase)
            && c.Column.Equals(column, StringComparison.OrdinalIgnoreCase));

    /// <summary>A key/value setting is secret when its key says so, such as <c>metadata.tmdb.apiKey</c>.</summary>
    public static bool IsSecretSetting(string table, string column, string? settingKey) =>
        table.Equals("AppSettings", StringComparison.OrdinalIgnoreCase)
        && column.Equals("Value", StringComparison.OrdinalIgnoreCase)
        && settingKey is not null
        && ContainsSecretWord(settingKey);

    private static bool ContainsSecretWord(string text) =>
        SecretWords.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
}
