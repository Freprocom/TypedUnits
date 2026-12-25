using System.Globalization;
using Xunit;

namespace TypedUnits.Tests;

/// <summary>A declaration of a unit that can't be read is an error of its own, and the only one.</summary>
public sealed class UnreadableTests
{
    [Fact]
    public Task TwoUnitsForOneNumber() => Analysis.CheckAsync("""
        record Trip([Metre, Second] double Length); // TU0010

        record Other([Metre][property: Second, Row] double Length); // TU0010

        delegate void Sink([Metre, Second] double x); // TU0010

        class C
        {
            [Metre, Second] double field; // TU0010
            [Metre, Metre] double twice; // TU0010

            [Metre, Second] double Property => 0; // TU0010
            double this[[Metre, Second] int i] => i; // TU0010

            [return: Metre, Second] // TU0010
            double Returned() => 0;

            static void Take([Metre] double metres) { }

            void M([Metre, Second] double x, [Metre] double m) // TU0010
            {
                Take(x);
                Take(field + Property + Returned() + new Trip(x).Length);
                x = m;
                field = m;

                void Local([Metre, Second] double y) { } // TU0010
                var lambda = ([Metre, Second] double y) => y; // TU0010
            }
        }
        """);

    [Fact]
    public Task ElementsThatCantBeRead() => Analysis.CheckAsync("""
        class C
        {
            [Metre(Element = "Length"), Second(Element = "Item1")] (double Length, double Time) twice; // TU0010
            [Metre(Element = "Inner"), Second(Element = "Inner.Net")] ((double Net, int Count) Inner, int Other) within; // TU0010
            [Metre(Element = "Inner.Net"), Second(Element = "Inner")] ((double Net, int Count) Inner, int Other) around; // TU0010
            [Metre(Element = "Lenght")] (double Length, double Time) misspelled; // TU0010
            [Metre(Element = "")] (double Length, double Time) unnamed; // TU0010
            [Metre(Element = "Length.Net")] (double Length, double Time) deeper; // TU0010
            [Metre(Element = "Name")] (double Length, string Name) text; // TU0010
            [Metre(Element = "Length")] double number; // TU0010
            [Metre(Element = "Length")] Func<(double Length, int Count)>? function; // TU0010
            [Metre, Second(Element = "Time")] (double Length, double Time) mixed; // TU0010
            [Metre(Element = "Rows")] (List<double> Rows, double[] Array) containers;

            static void Take([Metre] double metres) { }
            static void Share([Same(Element = "Item1")] (double, double) pair) { } // TU0010

            [return: Metre(Element = "Nett")] // TU0010
            static (double Net, double Gross) Weigh() => default;

            void M()
            {
                Take(misspelled.Length);
                Take(Weigh().Net);
                var (net, gross) = Weigh();
                Take(net);
                var weighed = Weigh();
                Take(weighed.Gross);
                Take(mixed.Time);
            }
        }
        """);

    [Fact]
    public async Task MessagesNameThePlace()
    {
        var all = await Analysis.DiagnoseAsync("""
            class C
            {
                [Metre, Second] double field;
                [Metre(Element = "Net"), Second(Element = "Item1")] (double Net, string Name) twice;
                [Metre(Element = "Name")] (double Net, string Name) text;
                [Metre(Element = "Nett")] (double Net, string Name) misspelled;
                [Metre(Element = "Net")] double number;
                [Metre, Second(Element = "Net")] (double Net, string Name) mixed;
                [Same(Element = "Net")] (double Net, string Name) same;
            }
            """);

        Assert.Equal(
            [
                "Second: The unit on field 'C.field' can't be read: it already has a unit",
                "Second(Element = \"Item1\"): The unit on element 'Item1' of field 'C.twice' can't be read: it already has a unit",
                "Metre(Element = \"Name\"): The unit on element 'Name' of field 'C.text' can't be read: 'string' isn't a number",
                "Metre(Element = \"Nett\"): The unit on field 'C.misspelled' can't be read: '(double Net, string Name)' has no element 'Nett'",
                "Metre(Element = \"Net\"): The unit on field 'C.number' can't be read: 'double' has no tuple, so it takes no Element",
                "Metre: The unit on field 'C.mixed' can't be read: it has no Element, but another unit there has one",
                "Same(Element = \"Net\"): The unit on element 'Net' of field 'C.same' can't be read: Same takes no Element",
            ],
            all.OrderBy(diagnostic => diagnostic.Location.SourceSpan.Start).Select(diagnostic =>
                diagnostic.Location.SourceTree!.GetText(TestContext.Current.CancellationToken).ToString(diagnostic.Location.SourceSpan)
                + ": " + diagnostic.GetMessage(CultureInfo.InvariantCulture)));
    }

    [Fact]
    public async Task InAReferencedAssembly()
    {
        var library = Analysis.Library("Scales", """
            public sealed class Gram : TypedUnits.Unit;
            public sealed class Ounce : TypedUnits.Unit;

            public static class Scale
            {
                [Gram, Ounce] public static decimal Held;
                [return: Gram(Element = "Nett")]
                public static (decimal Net, int Count) Weigh() => default;
            }
            """);
        var all = await Analysis.DiagnoseAsync(
            """
            class C
            {
                void M() => Console.WriteLine(Scale.Held + Scale.Held + Scale.Weigh().Net);
            }
            """,
            library);

        Assert.Equal(
            [
                "TU0010: The unit on field 'Scale.Held' of Scales can't be read: it already has a unit",
                "TU0010: The unit on return value of 'Weigh' of Scales can't be read: '(decimal Net, int Count)' has no element 'Nett'",
            ],
            all.Select(diagnostic => diagnostic.Id + ": " + diagnostic.GetMessage(CultureInfo.InvariantCulture)).Order(StringComparer.Ordinal));
    }
}
