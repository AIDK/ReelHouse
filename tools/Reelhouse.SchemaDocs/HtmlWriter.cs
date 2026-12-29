using System.Text.Json;

namespace Reelhouse.SchemaDocs;

/// <summary>Writes the interactive diagram as one file that works offline.</summary>
public static class HtmlWriter
{
    private const string Placeholder = "/*SCHEMA_JSON*/null";

    public static string Write(DatabaseSchema schema)
    {
        using var stream = typeof(HtmlWriter).Assembly.GetManifestResourceStream("template.html")
            ?? throw new InvalidOperationException("The HTML template is missing from the tool.");
        using var reader = new StreamReader(stream);

        // The default encoder escapes <, > and &, so no sample value can close the script element.
        var json = JsonSerializer.Serialize(schema, JsonSerializerOptions.Web);
        return reader.ReadToEnd().Replace(Placeholder, json, StringComparison.Ordinal);
    }
}
