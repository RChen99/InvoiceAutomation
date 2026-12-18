using InvoiceAutomation.Core;

namespace InvoiceAutomation.Generator;

public static class Program
{
    public static int Main(string[] args)
    {
        var parsed = GeneratorArguments.Parse(args);
        if (parsed.ShowHelp)
        {
            Console.WriteLine(GeneratorArguments.Usage);
            return 0;
        }

        if (parsed.Error is not null)
        {
            Console.Error.WriteLine(parsed.Error);
            Console.Error.WriteLine();
            Console.Error.WriteLine(GeneratorArguments.Usage);
            return 1;
        }

        try
        {
            var arguments = parsed.Arguments!;
            var request = new GenerationRequest(arguments.RowCount, arguments.ErrorCount, arguments.Seed);
            var errors = InvoiceGenerator.Generate(request, arguments.OutputDirectory, arguments.PairName);
            var billedName = InvoiceGenerator.BilledFile(arguments.PairName);
            var paidName = InvoiceGenerator.PaidFile(arguments.PairName);
            var answerName = InvoiceGenerator.AnswerKeyFile(arguments.PairName);
            Console.WriteLine($"Wrote {billedName}, {paidName}, and {answerName} to {Path.GetFullPath(arguments.OutputDirectory)}");
            Console.WriteLine($"Records: {arguments.RowCount}. Planted errors: {errors.Count}. Seed: {arguments.Seed}.");
            return 0;
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("The generator failed: " + ex.Message);
            return 1;
        }
    }
}
