using Reelhouse.Application.Configuration;
using Reelhouse.SchemaDocs;

const string Usage = "Usage: dotnet run --project tools/Reelhouse.SchemaDocs -- [--db <file>] [--out <folder>] [--rows <1-50>]";

var options = new ReelhouseOptions { DataFolder = Environment.GetEnvironmentVariable("Reelhouse__DataFolder") };
var database = Path.Combine(options.ResolveDataFolder(), "reelhouse.db");
var output = Path.Combine("docs", "schema");
var rows = 3;

for (var i = 0; i < args.Length; i += 2)
{
    var value = i + 1 < args.Length ? args[i + 1] : null;
    switch (args[i])
    {
        case "--db" when !string.IsNullOrWhiteSpace(value):
            database = value;
            break;
        case "--out" when !string.IsNullOrWhiteSpace(value):
            output = value;
            break;
        case "--rows" when int.TryParse(value, out var parsed) && parsed is >= 1 and <= 50:
            rows = parsed;
            break;
        default:
            Console.Error.WriteLine(Usage);
            return 2;
    }
}

try
{
    var schema = SchemaReader.Read(Path.GetFullPath(database), rows, DateTime.UtcNow);
    Directory.CreateDirectory(output);
    var markdown = Path.GetFullPath(Path.Combine(output, "schema.md"));
    var html = Path.GetFullPath(Path.Combine(output, "schema.html"));
    File.WriteAllText(markdown, MarkdownWriter.Write(schema));
    File.WriteAllText(html, HtmlWriter.Write(schema));
    Console.WriteLine($"Database: {schema.Source}");
    Console.WriteLine($"{schema.Tables.Count} tables, {schema.Relationships.Count} relationships, {schema.Triggers.Count} triggers, {schema.Views.Count} views.");
    Console.WriteLine($"Wrote {markdown}");
    Console.WriteLine($"Wrote {html}");
    return 0;
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}
