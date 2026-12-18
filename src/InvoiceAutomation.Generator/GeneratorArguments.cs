using System.Globalization;

namespace InvoiceAutomation.Generator;

/// <summary>
/// The command-line values for the generator.
/// </summary>
public sealed class GeneratorArguments
{
    public const string Usage = """
        Usage:
          InvoiceAutomation.Generator --rows <count> --errors <count> --seed <number> --output <folder>

        Options:
          --rows, -r      How many invoice records to create (0 or more)
          --errors, -e    How many mismatches to plant (0 through the row count)
          --seed, -s      Whole number that makes the same run repeatable
          --output, -o    Folder for billed.csv, paid.csv, and answer_key.csv
          --name, -n      Optional file prefix, such as april, which writes april_billed.csv
          --help, -h      Show this help

        Each record gets at most one planted error.
        """;

    public GeneratorArguments(int rowCount, int errorCount, int seed, string outputDirectory, string? pairName = null)
    {
        RowCount = rowCount;
        ErrorCount = errorCount;
        Seed = seed;
        OutputDirectory = outputDirectory;
        PairName = pairName;
    }

    public int RowCount { get; }

    public int ErrorCount { get; }

    public int Seed { get; }

    public string OutputDirectory { get; }

    public string? PairName { get; }

    public static ParseResult Parse(string[] args)
    {
        if (args.Length == 1 && IsHelp(args[0]))
        {
            return ParseResult.Help();
        }

        int? rows = null;
        int? errors = null;
        int? seed = null;
        string? output = null;
        string? pairName = null;

        for (var i = 0; i < args.Length; i++)
        {
            var token = args[i];
            if (IsHelp(token))
            {
                return ParseResult.Help();
            }

            switch (token)
            {
                case "--rows" or "-r":
                    if (rows is not null)
                    {
                        return ParseResult.Fail("--rows was provided more than once.");
                    }

                    if (!TryReadInt(args, ref i, "--rows", out var rowValue, out var rowError))
                    {
                        return ParseResult.Fail(rowError);
                    }

                    rows = rowValue;
                    break;

                case "--errors" or "-e":
                    if (errors is not null)
                    {
                        return ParseResult.Fail("--errors was provided more than once.");
                    }

                    if (!TryReadInt(args, ref i, "--errors", out var errorValue, out var errorError))
                    {
                        return ParseResult.Fail(errorError);
                    }

                    errors = errorValue;
                    break;

                case "--seed" or "-s":
                    if (seed is not null)
                    {
                        return ParseResult.Fail("--seed was provided more than once.");
                    }

                    if (!TryReadInt(args, ref i, "--seed", out var seedValue, out var seedError))
                    {
                        return ParseResult.Fail(seedError);
                    }

                    seed = seedValue;
                    break;

                case "--name" or "-n":
                    if (pairName is not null)
                    {
                        return ParseResult.Fail("--name was provided more than once.");
                    }

                    if (!TryReadText(args, ref i, "--name", out var nameValue, out var nameError))
                    {
                        return ParseResult.Fail(nameError);
                    }

                    pairName = nameValue;
                    break;

                case "--output" or "-o":
                    if (output is not null)
                    {
                        return ParseResult.Fail("--output was provided more than once.");
                    }

                    if (!TryReadText(args, ref i, "--output", out var outputValue, out var outputError))
                    {
                        return ParseResult.Fail(outputError);
                    }

                    output = outputValue;
                    break;

                default:
                    return ParseResult.Fail($"Unknown argument '{token}'.");
            }
        }

        var missing = new List<string>();
        if (rows is null)
        {
            missing.Add("--rows");
        }

        if (errors is null)
        {
            missing.Add("--errors");
        }

        if (seed is null)
        {
            missing.Add("--seed");
        }

        if (output is null)
        {
            missing.Add("--output");
        }

        if (missing.Count > 0)
        {
            return ParseResult.Fail("Missing " + string.Join(", ", missing) + ".");
        }

        return ParseResult.Ok(new GeneratorArguments(rows!.Value, errors!.Value, seed!.Value, output!, pairName));
    }

    private static bool IsHelp(string token)
    {
        return token is "--help" or "-h" or "-?" or "/?";
    }

    private static bool TryReadInt(string[] args, ref int index, string flag, out int number, out string error)
    {
        if (!TryReadText(args, ref index, flag, out var text, out error))
        {
            number = 0;
            return false;
        }

        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
        {
            error = $"{flag} needs a whole number, but got '{text}'.";
            return false;
        }

        error = "";
        return true;
    }

    private static bool TryReadText(string[] args, ref int index, string flag, out string value, out string error)
    {
        if (index + 1 >= args.Length || IsFlag(args[index + 1]))
        {
            value = "";
            error = $"{flag} needs a value.";
            return false;
        }

        index++;
        value = args[index];
        error = "";
        return true;
    }

    private static bool IsFlag(string token)
    {
        if (!token.StartsWith('-'))
        {
            return false;
        }

        return !int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out _);
    }
}

public sealed class ParseResult
{
    private ParseResult(GeneratorArguments? arguments, bool showHelp, string? error)
    {
        Arguments = arguments;
        ShowHelp = showHelp;
        Error = error;
    }

    public GeneratorArguments? Arguments { get; }

    public bool ShowHelp { get; }

    public string? Error { get; }

    public static ParseResult Ok(GeneratorArguments arguments) => new(arguments, false, null);

    public static ParseResult Help() => new(null, true, null);

    public static ParseResult Fail(string error) => new(null, false, error);
}
