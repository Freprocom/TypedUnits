using System.Globalization;
using Xunit;

namespace Freprocom.TypedUnits.Tests;

public sealed class MessageTests
{
    [Fact]
    public async Task DifferentUnitsNamesBothDeclarations()
    {
        var diagnostic = Assert.Single(await Analysis.DiagnoseAsync("""
            class Limits
            {
                [Metre] public double Reach { get; set; }

                bool Within([Second] double time) => Reach
                    > time;
            }
            """));

        Assert.Equal(
            "'time' is Second (parameter 'time', Test.cs:5), but 'Reach' is Metre (property 'Limits.Reach', Test.cs:3)",
            diagnostic.GetMessage(CultureInfo.InvariantCulture));
        Assert.Equal([4, 2], diagnostic.AdditionalLocations.Select(location => location.GetLineSpan().StartLinePosition.Line));
    }

    [Fact]
    public async Task ADeclarationThatNamesItselfIsNotRepeated()
    {
        var diagnostics = await Analysis.DiagnoseAsync("""
            class C
            {
                static void Take([Count<Trade>] int tp) { }
                void M([Second] double time)
                {
                    int hits = 0;
                    Take(hits);
                    Sharpe(time);
                }

                static void Sharpe([Metre] double returns) { }
            }
            """);

        Assert.Equal(
            [
                "'hits' has no unit, but parameter 'tp' is Count<Trade> (Test.cs:3)",
                "'time' is Second (parameter 'time', Test.cs:4), but parameter 'returns' is Metre (Test.cs:11)",
            ],
            diagnostics.OrderBy(diagnostic => diagnostic.Location.SourceSpan.Start)
                .Select(diagnostic => diagnostic.GetMessage(CultureInfo.InvariantCulture)));
    }
}
