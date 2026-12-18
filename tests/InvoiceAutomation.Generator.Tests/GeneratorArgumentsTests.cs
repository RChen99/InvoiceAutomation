namespace InvoiceAutomation.Generator.Tests;

public class GeneratorArgumentsTests
{
    [Fact]
    public void ParsesTheLongNames()
    {
        var parsed = GeneratorArguments.Parse(
            ["--rows", "1000", "--errors", "10", "--seed", "42", "--output", "out"]);

        Assert.Null(parsed.Error);
        Assert.False(parsed.ShowHelp);
        Assert.Equal(1000, parsed.Arguments!.RowCount);
        Assert.Equal(10, parsed.Arguments.ErrorCount);
        Assert.Equal(42, parsed.Arguments.Seed);
        Assert.Equal("out", parsed.Arguments.OutputDirectory);
    }

    [Fact]
    public void ParsesTheShortNames()
    {
        var parsed = GeneratorArguments.Parse(["-r", "5", "-e", "1", "-s", "-3", "-o", "data"]);

        Assert.Null(parsed.Error);
        Assert.Equal(5, parsed.Arguments!.RowCount);
        Assert.Equal(1, parsed.Arguments.ErrorCount);
        Assert.Equal(-3, parsed.Arguments.Seed);
        Assert.Equal("data", parsed.Arguments.OutputDirectory);
    }

    [Fact]
    public void Help_DoesNotLookLikeAnError()
    {
        var parsed = GeneratorArguments.Parse(["--help"]);

        Assert.True(parsed.ShowHelp);
        Assert.Null(parsed.Error);
        Assert.Null(parsed.Arguments);
    }

    [Fact]
    public void RejectsAnUnknownArgument()
    {
        var parsed = GeneratorArguments.Parse(["--rows", "1", "--nope", "2"]);

        Assert.Contains("Unknown argument", parsed.Error);
    }

    [Fact]
    public void RejectsAMissingValue()
    {
        var parsed = GeneratorArguments.Parse(["--rows"]);

        Assert.Contains("--rows needs a value", parsed.Error);
    }

    [Fact]
    public void RejectsAValueThatIsNotAWholeNumber()
    {
        var parsed = GeneratorArguments.Parse(["--rows", "ten", "--errors", "1", "--seed", "1", "--output", "out"]);

        Assert.Contains("whole number", parsed.Error);
    }

    [Fact]
    public void NamesEveryMissingOption()
    {
        var parsed = GeneratorArguments.Parse(Array.Empty<string>());

        Assert.Contains("--rows", parsed.Error);
        Assert.Contains("--errors", parsed.Error);
        Assert.Contains("--seed", parsed.Error);
        Assert.Contains("--output", parsed.Error);
    }

    [Fact]
    public void Main_WritesTheThreeFiles()
    {
        using var directory = new TempOutput();
        var code = Program.Main(["--rows", "12", "--errors", "4", "--seed", "8", "--output", directory.Path]);

        Assert.Equal(0, code);
        Assert.True(File.Exists(Path.Combine(directory.Path, "billed.csv")));
        Assert.True(File.Exists(Path.Combine(directory.Path, "paid.csv")));
        Assert.True(File.Exists(Path.Combine(directory.Path, "answer_key.csv")));
        Assert.Empty(FileOracle.FindProblems(directory.Path));
    }

    [Fact]
    public void Main_Returns1_WhenTheErrorCountIsTooHigh()
    {
        using var directory = new TempOutput();
        var code = Program.Main(["--rows", "2", "--errors", "5", "--seed", "1", "--output", directory.Path]);

        Assert.Equal(1, code);
    }

    [Fact]
    public void Main_Returns0_ForHelp()
    {
        Assert.Equal(0, Program.Main(["--help"]));
    }
}
