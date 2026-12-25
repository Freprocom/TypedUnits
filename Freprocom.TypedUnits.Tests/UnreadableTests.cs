using System.Globalization;
using Xunit;

namespace Freprocom.TypedUnits.Tests;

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
    public Task UnitsOnAccessors() => Analysis.CheckAsync("""
        class C
        {
            int Got
            {
                [return: Metre] // TU0010
                get => 0;
            }

            int Set
            {
                get => 0;
                [param: Metre] // TU0010
                set { }
            }

            int Initialised
            {
                get;
                [param: Metre] // TU0010
                init;
            }

            int Returned
            {
                get => 0;
                [return: Metre] // TU0010
                set { }
            }

            int this[int i]
            {
                [return: Metre] // TU0010
                get => i;
                [param: Metre] // TU0010
                set { }
            }

            [Metre] int Both
            {
                [return: Second] // TU0010
                get => 0;
            }

            event Action<int> Changed
            {
                [param: Metre] // TU0010
                add { }
                [return: Metre] // TU0010
                remove { }
            }

            [param: Metre] // TU0010
            event Action<int>? Kept;

            static void Take([Metre] int metres) { }
            static void Time([Second] int seconds) { }

            void M()
            {
                Take(Got);
                Take(Set);
                Take(Initialised);
                Take(Returned);
                Take(this[0]);
                Take(Both);
                Time(Both); // TU0001
                Kept?.Invoke(1);
            }
        }

        class Derived : Base
        {
            public override int Length => 0;

            static void Take([Metre] int metres) { }

            void M() => Take(Length);
        }

        class Base
        {
            public virtual int Length
            {
                [return: Metre] // TU0010
                get => 0;
            }
        }
        """);

    [Fact]
    public async Task AccessorMessagesSayWhereToWriteTheUnit()
    {
        var all = await Analysis.DiagnoseAsync("""
            class C
            {
                int P { [return: Metre] get => 0; }
                int this[int i] { get => i; [param: Metre] set { } }
                event Action<int> E { [param: Metre] add { } remove { } }
            }
            """);

        Assert.Equal(
            [
                "The unit on the return value of the get accessor of property 'C.P' can't be read: write it on the property",
                "The unit on the value of the set accessor of indexer 'C.this[]' can't be read: write it on the indexer",
                "The unit on the value of the add accessor of event 'C.E' can't be read: an event takes no unit, but the parameters of a delegate do",
            ],
            all.OrderBy(diagnostic => diagnostic.Location.SourceSpan.Start)
                .Select(diagnostic => diagnostic.GetMessage(CultureInfo.InvariantCulture)));
    }

    [Fact]
    public async Task AnAccessorInAReferencedAssembly()
    {
        var library = Analysis.Library("Scales", """
            public sealed class Gram : Freprocom.TypedUnits.Unit;

            public static class Scale
            {
                public static int Held { [return: Gram] get => 0; }
            }
            """);
        var all = await Analysis.DiagnoseAsync(
            """
            class C
            {
                void M([Metre] int m) => m = Scale.Held + Scale.Held;
            }
            """,
            library);

        Assert.Equal(
            "The unit on the return value of the get accessor of property 'Scale.Held' of Scales can't be read: write it on the property",
            Assert.Single(all).GetMessage(CultureInfo.InvariantCulture));
    }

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
            public sealed class Gram : Freprocom.TypedUnits.Unit;
            public sealed class Ounce : Freprocom.TypedUnits.Unit;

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
