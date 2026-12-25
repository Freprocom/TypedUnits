using System.Globalization;
using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>A unit on the backing field of an auto-property says nothing, so it is an error.</summary>
public sealed class BackingFieldTests
{
    [Fact]
    public Task OnAnAutoProperty() => Analysis.CheckAsync("""
        record Trip([field: Metre] double Length); // TU0010

        class C
        {
            [field: Metre] double Auto { get; set; } // TU0010
            [field: Metre] static double Shared { get; } // TU0010
            [field: Metre] double Initialized { get; init; } = 1; // TU0010
            [field: Metre] double Used { get => field; set => field = 1; }
            [field: Obsolete] double Marked { get; set; }
        }
        """);

    [Fact]
    public async Task TheMessageSaysWhereToWriteIt()
    {
        var all = await Analysis.DiagnoseAsync("""
            class C
            {
                [field: Metre] double Length { get; set; }
            }
            """);

        Assert.Equal(
            "The unit on the backing field of property 'C.Length' can't be read: write it on the property",
            Assert.Single(all).GetMessage(CultureInfo.InvariantCulture));
    }
}
