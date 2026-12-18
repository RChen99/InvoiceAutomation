using System.Text;

namespace InvoiceAutomation.Core.Csv;

/// <summary>
/// Reads and writes one CSV line. Fields that contain a comma, a quote, or a new line are wrapped in quotes.
/// </summary>
public static class CsvFields
{
    public static string Format(params string?[] fields)
    {
        var builder = new StringBuilder();
        for (var i = 0; i < fields.Length; i++)
        {
            if (i > 0)
            {
                builder.Append(',');
            }

            builder.Append(Escape(fields[i]));
        }

        return builder.ToString();
    }

    public static string Escape(string? value)
    {
        value ??= "";
        var needsQuotes = value.Contains('"') || value.Contains(',') || value.Contains('\n') || value.Contains('\r');
        if (!needsQuotes)
        {
            return value;
        }

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    public static List<string> Parse(string line)
    {
        var fields = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < line.Length; i++)
        {
            var character = line[i];
            if (inQuotes)
            {
                if (character != '"')
                {
                    current.Append(character);
                    continue;
                }

                var nextIsEscapedQuote = i + 1 < line.Length && line[i + 1] == '"';
                if (nextIsEscapedQuote)
                {
                    current.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = false;
                }
            }
            else if (character == '"')
            {
                inQuotes = true;
            }
            else if (character == ',')
            {
                fields.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(character);
            }
        }

        if (inQuotes)
        {
            throw new FormatException("A quoted value was not closed.");
        }

        fields.Add(current.ToString());
        return fields;
    }
}
