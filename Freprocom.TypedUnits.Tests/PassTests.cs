using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>The work on a member must not grow with the number of its locals times the number of its operations.</summary>
public sealed class PassTests
{
    private const int Locals = 1000;
    private const int Lambdas = 50;

    [Fact]
    public async Task ThousandsOfLocalsNeedAFewPasses()
    {
        var chain = string.Concat(Enumerable.Range(2, Locals - 1).Select(i => $"        var x{i} = x{i - 1} + 1;\n"));
        var texts = string.Concat(Enumerable.Range(1, Locals).Select(i => $"        var t{i} = text + text;\n"));
        // Lambdas must not bring the passes back: each one here needs the one before it.
        var lambdas = string.Concat(Enumerable.Range(2, Lambdas - 1)
            .Select(i => $"        var s{i} = s{i - 1}.Select(v => v + x{Locals}).Where(v => v > 0);\n"));
        var source = "class C\n{\n    void M(int raw, string text, int[] source)\n    {\n        var x1 = raw + 1;\n" + chain + texts
            + "        var s1 = source.Select(v => v + 1);\n" + lambdas
            + "        var total = s1.Aggregate(0, (sum, v) => sum + v);\n    }\n}\n";

        var (passes, time) = await Analysis.MeasureAsync(source);

        TestContext.Current.TestOutputHelper?.WriteLine($"{passes} passes, {time.TotalSeconds:F3} s");
        Assert.True(passes <= 6, $"{passes} passes, {time.TotalSeconds:F3} s");
    }

    [Fact]
    public async Task LocalsThatWriteThemselvesNeedAFewPasses()
    {
        var body = string.Concat(Enumerable.Range(1, Locals).Select(i => $"        var a{i} = 0;\n        a{i} = a{i} + 1;\n"));

        var (passes, time) = await Analysis.MeasureAsync("class C\n{\n    void M()\n    {\n" + body + "    }\n}\n");

        TestContext.Current.TestOutputHelper?.WriteLine($"{passes} passes, {time.TotalSeconds:F3} s");
        Assert.True(passes <= 4, $"{passes} passes, {time.TotalSeconds:F3} s");
    }

    [Fact]
    public async Task LocalContainersPassedOnNeedAFewPasses()
    {
        var chain = string.Concat(Enumerable.Range(2, Lambdas - 1).Select(i => $"        var c{i} = c{i - 1}.Concat(source).ToArray();\n"));
        var source = "class C\n{\n    void M(int[] source)\n    {\n        var c1 = source.ToArray();\n" + chain + "    }\n}\n";

        var (passes, time) = await Analysis.MeasureAsync(source);

        TestContext.Current.TestOutputHelper?.WriteLine($"{passes} passes, {time.TotalSeconds:F3} s");
        Assert.True(passes <= 4, $"{passes} passes, {time.TotalSeconds:F3} s");
    }
}
