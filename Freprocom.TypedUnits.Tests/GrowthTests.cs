using System.Globalization;
using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>Allocations are counted for the whole process, so nothing else runs beside these tests.</summary>
[CollectionDefinition(nameof(GrowthTests), DisableParallelization = true)]
[Collection(nameof(GrowthTests))]
public sealed class GrowthTests
{
    private const int Locals = 1000;

    /// <summary>A source this many times as long may cost twice that: a cost by the square of its length is four times that.</summary>
    private const int Times = 4;

    [Theory]
    [InlineData("var x{1} = x{0} * 1;")]
    [InlineData("var x{1} = x{0} + decimal.Parse(s);")]
    [InlineData("var x{1} = decimal.Parse(s);\n        x0 += x{1};")]
    public async Task LocalsThatFeedEachOtherAllocateAsTheSourceGrows(string write)
    {
        // What is allocated only once, as for code that runs for the first time, isn't counted.
        await AllocatedAsync(write, Locals);
        var small = await AllocatedAsync(write, Locals);
        var large = await AllocatedAsync(write, Times * Locals);

        Assert.True(large < 2 * Times * small, $"{small} bytes, then {large} bytes for {Times} times the locals");
    }

    [Fact]
    public async Task AListOfManyArgumentsAllocatesAsTheSourceGrows()
    {
        await ListAllocatedAsync(Locals);
        var small = await ListAllocatedAsync(Locals);
        var large = await ListAllocatedAsync(Times * Locals);

        Assert.True(large < 2 * Times * small, $"{small} bytes, then {large} bytes for {Times} times the arguments");
    }

    [Fact]
    public async Task ASumOfManyTermsAllocatesAsTheSourceGrows()
    {
        await SumAllocatedAsync(Locals);
        var small = await SumAllocatedAsync(Locals);
        var large = await SumAllocatedAsync(Times * Locals);

        Assert.True(large < 2 * Times * small, $"{small} bytes, then {large} bytes for {Times} times the terms");
    }

    private static async Task<long> SumAllocatedAsync(int terms)
    {
        var source = "class C\n{\n    double M([Metre] double m) => " + string.Join(" + ", Enumerable.Repeat("m", terms)) + ";\n}\n";

        var before = GC.GetTotalAllocatedBytes(precise: true);
        await Analysis.MeasureAsync(source);
        return GC.GetTotalAllocatedBytes(precise: true) - before;
    }

    /// <summary>One list whose numbers go to two units, each from a local of its own.</summary>
    private static async Task<long> ListAllocatedAsync(int arguments)
    {
        var locals = string.Concat(Enumerable.Range(0, arguments)
            .Select(i => string.Format(CultureInfo.InvariantCulture, "        var x{0} = decimal.Parse(s);\n", i)));
        var passed = string.Join(", ", Enumerable.Range(0, arguments).Select(i => "x" + i.ToString(CultureInfo.InvariantCulture)));
        var source = "class C\n{\n    static void Take([Second] decimal first, [Metre] params decimal[] others) { }\n\n"
            + "    void M(string s)\n    {\n" + locals + "        Take(" + passed + ");\n    }\n}\n";

        var before = GC.GetTotalAllocatedBytes(precise: true);
        await Analysis.MeasureAsync(source);
        return GC.GetTotalAllocatedBytes(precise: true) - before;
    }

    private static async Task<long> AllocatedAsync(string write, int locals)
    {
        var chain = string.Concat(Enumerable.Range(1, locals - 1)
            .Select(i => "        " + string.Format(CultureInfo.InvariantCulture, write, i - 1, i) + "\n"));
        var source = "class C\n{\n    [Metre] decimal held;\n\n    void M(string s)\n    {\n        var x0 = decimal.Parse(s);\n"
            + chain + "        held = x0;\n    }\n}\n";

        var before = GC.GetTotalAllocatedBytes(precise: true);
        await Analysis.MeasureAsync(source);
        return GC.GetTotalAllocatedBytes(precise: true) - before;
    }
}
