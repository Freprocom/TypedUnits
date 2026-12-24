using Xunit;

namespace TypedUnits.Tests;

/// <summary>The work on a member must not grow with the number of its locals times the number of its operations.</summary>
public sealed class PassTests
{
    private const int Locals = 1000;

    [Fact]
    public async Task ThousandsOfLocalsNeedAFewPasses()
    {
        var chain = string.Concat(Enumerable.Range(2, Locals - 1).Select(i => $"        var x{i} = x{i - 1} + 1;\n"));
        var texts = string.Concat(Enumerable.Range(1, Locals).Select(i => $"        var t{i} = text + text;\n"));
        var source = "class C\n{\n    void M(int raw, string text)\n    {\n        var x1 = raw + 1;\n" + chain + texts + "    }\n}\n";

        var (passes, time) = await Analysis.MeasureAsync(source);

        TestContext.Current.TestOutputHelper?.WriteLine($"{passes} passes, {time.TotalSeconds:F3} s");
        Assert.True(passes <= 4, $"{passes} passes, {time.TotalSeconds:F3} s");
    }
}
