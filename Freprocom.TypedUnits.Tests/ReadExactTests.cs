using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>A number that was read as a floating one isn't exact, and one that was read claims no range.</summary>
public sealed class ReadExactTests
{
    [Fact]
    public Task ReadAsAFloatingNumberIntoAnExactUnit() => Analysis.CheckAsync("""
        using System.Text.Json;

        [Exact] sealed class Usd : Unit;

        class C
        {
            [Usd] decimal fee;

            [return: Same] static double Parsed(string s) => double.Parse(s);

            [return: Same] static async Task<float> Later(string s) => await Task.FromResult(float.Parse(s));

            static bool Try(string s, [Same] out double value) => double.TryParse(s, out value);

            [Same] double Raw => 0;

            async Task M(string s, JsonElement json, bool flag, string[] texts)
            {
                fee = (decimal)json.GetDouble(); // TU0008
                fee = (decimal)double.Parse(s); // TU0008
                fee = (decimal?)float.Parse(s) ?? 0; // TU0008
                fee = Convert.ToDecimal(double.Parse(s)); // TU0008
                fee = (decimal)(double.Parse(s) * 100); // TU0008
                fee = (decimal)-Math.Abs(double.Parse(s)); // TU0008
                fee = (decimal)(double)decimal.Parse(s); // TU0008
                fee = (decimal)Convert.ToDouble(decimal.Parse(s)); // TU0008
                fee = flag ? (decimal)double.Parse(s) : fee; // TU0008
                fee += (decimal)double.Parse(s); // TU0008
                fee = ((decimal)double.Parse(s)).As<Usd>(); // TU0008
                fee = (decimal)Parsed(s); // TU0008
                fee = (decimal)await Later(s); // TU0008
                fee = (decimal)Raw; // TU0008
                fee = (decimal)texts.Select(double.Parse).Max(); // TU0008
                Try(s, out var tried);
                fee = (decimal)tried; // TU0008
                fee = flag ? decimal.Parse(s) : (decimal)double.Parse(s); // TU0008
                fee = decimal.Parse(s);
            }

            void ThroughALocal(string s)
            {
                var read = double.Parse(s);
                fee = (decimal)read; // TU0008

                var converted = (decimal)double.Parse(s);
                fee = converted; // TU0008

                var scaled = double.Parse(s);
                fee = (decimal)(scaled * 100); // TU0008

                var compared = double.Parse(s);
                var above = (decimal)compared > fee; // TU0008

                var held = fee;
                held = (decimal)double.Parse(s); // TU0008
            }
        }
        """);

    [Fact]
    public async Task AFloatingDeclarationIsReportedOnce()
    {
        var all = await Analysis.DiagnoseAsync("""
            [Exact] sealed class Usd : Unit;

            class C
            {
                [Usd] double wrong = double.Parse("1");
            }
            """);

        Assert.Equal("TU0008", Assert.Single(all).Id);
    }

    [Fact]
    public Task OnlyAnExactUnitAsks() => Analysis.CheckAsync("""
        [Exact] sealed class Usd : Unit;
        [InRange(0, 1)] sealed class Share : Unit;

        class C
        {
            [Metre] decimal length;
            [Share] double share;

            void M(string s)
            {
                length = (decimal)double.Parse(s);
                share = double.Parse(s);
                var read = double.Parse(s);
                share = read;
                length = (decimal)double.Parse(s) * 2;
            }
        }
        """);
}
