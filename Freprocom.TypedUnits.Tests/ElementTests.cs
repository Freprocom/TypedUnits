using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>A unit written for an element of a tuple, inside the declared type too.</summary>
public sealed class ElementTests
{
    private const string Scale = """
        [Exact] sealed class Gram : Unit;

        sealed class Scale
        {
            [Gram] public decimal Held;
            static void Take([Gram] decimal grams) { }
            static void Time([Second] decimal seconds) { }
            [return: Gram(Element = "Net"), Plain(Element = "Count")]
            static (decimal Net, int Count) Weigh([Gram] decimal grams) => (grams, 1);
            [return: Gram(Element = "Net"), Plain(Element = "Count")]
            static Task<(decimal Net, int Count)> WeighLater([Gram] decimal grams) => Task.FromResult(Weigh(grams));
            [return: Gram(Element = "Item1")]
            static (decimal Net, int Count)? Find() => null;

        """;

    [Fact]
    public Task Member() => Analysis.CheckAsync(Scale + """
            void M([Gram] decimal grams)
            {
                Take(Weigh(grams).Net);
                Take(Weigh(grams).Item1);
                Time(Weigh(grams).Net); // TU0001
                Take(Weigh(grams).Count); // TU0002
            }
        }
        """);

    [Fact]
    public Task Deconstructed() => Analysis.CheckAsync(Scale + """
            void M([Gram] decimal grams)
            {
                (decimal net, int count) = Weigh(grams);
                Take(net);
                Time(net); // TU0001
                Take(count); // TU0002
            }
        }
        """);

    [Fact]
    public Task Awaited() => Analysis.CheckAsync(Scale + """
            async Task M([Gram] decimal grams)
            {
                (decimal net, int count) = await WeighLater(grams);
                Take(net);
                Take(count); // TU0002
                Time((await WeighLater(grams).ConfigureAwait(false)).Net); // TU0001
                Time(WeighLater(grams).Result.Net); // TU0001
            }
        }
        """);

    [Fact]
    public Task ListOfTuples() => Analysis.CheckAsync(Scale + """
            void M([Gram] decimal grams)
            {
                List<(decimal Net, int Count)> log = [];
                log.Add((grams, 1));
                foreach ((decimal Net, int Count) row in log)
                {
                    Take(row.Net);
                    Time(row.Net); // TU0001
                }

                List<(decimal Net, int Count)> weighed = [Weigh(grams)];
                foreach ((decimal Net, int Count) row in weighed)
                {
                    Take(row.Net);
                    Take(row.Count); // TU0002
                }
            }
        }
        """);

    [Fact]
    public Task LocalTuple() => Analysis.CheckAsync(Scale + """
            void M([Gram] decimal grams)
            {
                var pair = (Net: grams, Count: 1);
                Take(pair.Net);
                Time(pair.Net); // TU0001
            }
        }
        """);

    [Fact]
    public Task SummedOverATupleMember() => Analysis.CheckAsync(Scale + """
            void M([Gram] decimal grams)
            {
                Held = new[] { grams }.Sum(g => Weigh(g).Net);
                Time(new[] { grams }.Sum(g => Weigh(g).Net)); // TU0001
                Held = new[] { grams }.Sum(g => Weigh(g).Count); // TU0002
            }
        }
        """);

    [Fact]
    public Task NullableMatched() => Analysis.CheckAsync(Scale + """
            void M([Gram] decimal grams)
            {
                (decimal Net, int Count)? w = Weigh(grams);
                if (w is { } v)
                {
                    Take(v.Net);
                    Time(v.Net); // TU0001
                    Take(v.Count); // TU0002
                }

                Time(w.Value.Net); // TU0001
            }
        }
        """);

    [Fact]
    public Task ConditionalOnANullableTuple() => Analysis.CheckAsync(Scale + """
            void M([Gram] decimal grams)
            {
                var w = Find();
                Held = w?.Net ?? grams;
                Time(w?.Net ?? 0); // TU0001
                Held = w?.Count ?? grams; // TU0002
            }
        }
        """);

    [Fact]
    public Task EveryPlaceAUnitCanBeWritten() => Analysis.CheckAsync("""
        record Segment([Metre(Element = "Item1")] (double, double) Span, [property: Metre(Element = "Item2")] (double, double) Back);

        class C
        {
            [Metre(Element = "Length"), Second(Element = "Time")] (double Length, double Time) field;
            [Metre(Element = "Length")] List<(double Length, double Time)> Property { get; } = [];
            [Metre(Element = "Length")] (double Length, double Time)[] array = [];
            [Metre(Element = "Length")] IReadOnlyList<(double Length, double Time)> read = [];
            [Metre(Element = "Inner.Net"), Second(Element = "Time")] ((double Net, int Count) Inner, double Time) nested;
            [Metre(Element = "Inner")] ((double Net, double Gross) Inner, double Time) whole;

            static void Take([Metre] double metres) { }
            static void Time([Second] double seconds) { }

            [return: Metre(Element = "Length")]
            static ValueTask<(double Length, double Time)> Later() => default;

            async Task M([Metre(Element = "Length")] (double Length, double Other) given, Segment row)
            {
                Take(field.Length);
                Take(field.Time); // TU0001
                Time(Property[0].Length); // TU0001
                Time(array[0].Length); // TU0001
                Time(read.First().Length); // TU0001
                Time(read.Select(r => r.Length).Sum()); // TU0001
                Take(nested.Inner.Net);
                Time(nested.Inner.Net); // TU0001
                Take(nested.Time); // TU0001
                var ((net, count), time) = nested;
                Time(net); // TU0001
                Time(whole.Inner.Gross); // TU0001
                Time((await Later()).Length); // TU0001
                Time(given.Length); // TU0001
                Time(row.Span.Item1); // TU0001
                Time(row.Back.Item2); // TU0001
            }
        }
        """);

    [Fact]
    public Task ReturnedTuplesAreHeldElementByElement() => Analysis.CheckAsync("""
        [Exact] sealed class Gram : Unit;
        [InRange(0, 100)] sealed class Percent : Unit;

        class C
        {
            [return: Gram(Element = "Net"), Plain(Element = "Count")]
            (decimal Net, int Count) Right([Gram] decimal grams, bool b) => b ? (grams, 1) : (0, 0);

            [return: Gram(Element = "Net")]
            (decimal Net, int Count) Wrong([Second] decimal seconds) => (seconds, 1); // TU0001

            [return: Gram(Element = "Net")]
            (decimal Net, int Count) Bare(decimal number) => (number, 1); // TU0002

            [return: Gram(Element = "Net"), Plain(Element = "Count")]
            (decimal Net, decimal Count) Given([Gram] decimal grams) => (grams, grams); // TU0001

            [return: Percent(Element = "Share")]
            (double Share, int Count) Outside() => (101, 1); // TU0006

            [return: Percent(Element = "Share")]
            (double Share, int Count) OutsideOne(bool b) => b
                ? (1, 1)
                : (-1, 1); // TU0006

            [return: Gram(Element = "Net")]
            (decimal Net, int Count) Chosen([Gram] decimal grams, decimal number, bool b) => b
                ? (grams, 1)
                : (number, 2); // TU0002

            static (decimal Net, int Count) Undeclared() => default;

            [return: Gram(Element = "Net"), Gram(Element = "Gross")]
            (decimal Net, decimal Gross) Whole() => Undeclared() is var (n, c) ? Pair(n) : default; // TU0002

            static (decimal, decimal) Pair(decimal n) => (n, n);

            [return: Gram(Element = "Net")]
            (double Net, int Count) Floating() => default; // TU0008

            [return: Gram(Element = "Net")]
            Task<(decimal Net, int Count)> Later(decimal number) => Task.FromResult((number, 1)); // TU0002

            [return: Gram(Element = "Net")]
            IEnumerable<(decimal Net, int Count)> Each([Second] decimal seconds)
            {
                yield return (seconds, 1); // TU0001
            }

            void M([Second] decimal seconds)
            {
                [return: Gram(Element = "Net")]
                (decimal Net, int Count) Local() => (seconds, 1); // TU0001

                var lambda = [return: Gram(Element = "Net")] (decimal Net, int Count) () => (seconds, 1); // TU0001
            }
        }
        """);

    [Fact]
    public Task WritesAreHeldElementByElement() => Analysis.CheckAsync("""
        record Segment([Metre(Element = "Item1")] (double, double) Span);

        class C
        {
            [Metre(Element = "Length")] (double Length, int Count) field;
            [Metre(Element = "Length")] List<(double Length, int Count)> list = [];
            [Metre(Element = "Length")] (double Length, int Count)[] array = [];
            [Metre(Element = "Length")] (double Length, int Count)? maybe;
            [Metre(Element = "Length")] (double Length, int Count) Initialized { get; set; } = (1, 1);

            static (double, int) Undeclared() => (1, 1);
            static void Take([Metre(Element = "Item1")] (double, int) pair) { }
            static void Fill([Second(Element = "Item1")] out (double, int) pair) => pair = default;

            void M([Metre] double m, [Second] double s, double p)
            {
                field = (m, 1);
                field = default;
                maybe = null;
                field = (s, 1); // TU0001
                field = (p, 1); // TU0002
                field = Undeclared(); // TU0002
                maybe = (s, 1); // TU0001
                field.Length = s; // TU0001
                field.Length = p; // TU0002
                list.Add((s, 1)); // TU0001
                list[0] = (p, 1); // TU0002
                array[0] = (s, 1); // TU0001
                array = [(m, 1), (p, 1)]; // TU0002
                list = new List<(double Length, int Count)> { (m, 1), (s, 1) }; // TU0001
                Take((s, 1)); // TU0001
                _ = new Segment((p, 1)); // TU0002
                Fill(out field); // TU0001
                var copy = field;
                Take(copy);
                (field.Length, field.Count) = (s, 1); // TU0001
            }
        }
        """);

    [Fact]
    public Task Inherited() => Analysis.CheckAsync("""
        interface IScale
        {
            [return: Metre(Element = "Net")]
            (double Net, double Time) Weigh([Metre(Element = "Item1")] (double, int) pair);
        }

        abstract class Base
        {
            [Metre(Element = "Net")] public abstract (double Net, double Time) Last { get; }
        }

        class Derived : Base, IScale
        {
            public override (double Net, double Time) Last => (1, 1);
            public (double Net, double Time) Weigh((double, int) pair) => (pair.Item1, 1);

            static void Time([Second] double seconds) { }

            void M()
            {
                Time(Weigh(default).Net); // TU0001
                Time(Last.Net); // TU0001
            }
        }

        class Added : IScale
        {
            [return: Second(Element = "Time")]
            public (double Net, double Time) Weigh((double, int) pair) => default;

            static void Take([Metre] double metres) { }

            void M()
            {
                Take(Weigh(default).Net);
                Take(Weigh(default).Time); // TU0001
            }
        }

        class Other : IScale
        {
            [return: Second(Element = "Net")]
            public (double Net, double Time) Weigh((double, int) pair) => default; // TU0001
        }

        interface IWhole
        {
            [return: Metre]
            (double Net, double Gross) Both();
        }

        class Narrowed : IWhole
        {
            [return: Metre(Element = "Net")]
            public (double Net, double Gross) Both() => default;

            static void Time([Second] double seconds) { }

            void M() => Time(Both().Gross); // TU0001
        }
        """);

    [Fact]
    public Task StrictModeAsksForEveryElement() => Analysis.CheckProgramAsync("""
        using Freprocom.TypedUnits;
        using System.Collections.Generic;

        [assembly: StrictUnits]

        public sealed class Gram : Unit;

        public class Scale
        {
            [return: Gram(Element = "Net"), Plain(Element = "Count")]
            public (decimal Net, int Count, string Name) All() => default;

            [return: Gram(Element = "Net")]
            public (decimal Net, int Count) Half() => default; // TU0003

            [Gram(Element = "Inner.Net")]
            public List<((decimal Net, int Count) Inner, string Name)> Nested = new(); // TU0003
        }
        """);

    [Fact]
    public async Task ReadFromAReferencedAssembly()
    {
        var library = Analysis.Library("Scales", """
            public sealed class Gram : Freprocom.TypedUnits.Unit;

            public static class Scale
            {
                [return: Gram(Element = "Net")]
                public static (decimal Net, int Count) Weigh() => default;
            }
            """);
        await Analysis.CheckAsync(
            """
            class C
            {
                void M([Second] decimal s)
                {
                    s = Scale.Weigh().Net; // TU0001
                    s = Scale.Weigh().Count; // TU0002
                }
            }
            """,
            library);
    }

    [Fact]
    public Task ExactElementsThatAGenericPutsInAFloatingType() => Analysis.CheckAsync("""
        [Exact] sealed class Gram : Unit;

        abstract class Base<T>
        {
            [return: Gram(Element = "Net")]
            public abstract (T Net, int Count) Weigh();
        }

        class Floats : Base<double>
        {
            public override (double Net, int Count) Weigh() => default; // TU0008
        }

        abstract class Any<T>
        {
            public abstract T Get();
        }

        class Narrowed : Any<(double Net, int Count)>
        {
            [return: Gram(Element = "Net")]
            public override (double Net, int Count) Get() => default; // TU0008
        }

        class C
        {
            [Gram(Element = "Inner.Net")] ((double Net, int Count) Inner, int Other) nested; // TU0008

            [return: Gram(Element = "Net")]
            static (T Net, int Count) Of<T>(T net) => default;

            void M()
            {
                var exact = Of(1m);
                var floating = Of(1.0); // TU0008
            }
        }
        """);

    [Fact]
    public Task InheritedInNestedTuples() => Analysis.CheckAsync("""
        interface IScale
        {
            [return: Metre(Element = "Inner.Net")]
            ((double Net, double Gross) Inner, double Other) Weigh();
        }

        class Scale : IScale
        {
            [return: Second(Element = "Inner.Gross")]
            public ((double Net, double Gross) Inner, double Other) Weigh() => default;

            static void Take([Metre] double metres) { }

            void M()
            {
                Take(Weigh().Inner.Net);
                Take(Weigh().Inner.Gross); // TU0001
            }
        }
        """);
}
