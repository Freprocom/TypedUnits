using System.Globalization;
using Xunit;

namespace TypedUnits.Tests;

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
            "'time' is Second (declared by parameter 'time', Test.cs:5), but 'Reach' is Metre (declared by property 'Limits.Reach', Test.cs:3)",
            diagnostic.GetMessage(CultureInfo.InvariantCulture));
        Assert.Equal([4, 2], diagnostic.AdditionalLocations.Select(location => location.GetLineSpan().StartLinePosition.Line));
    }
}
