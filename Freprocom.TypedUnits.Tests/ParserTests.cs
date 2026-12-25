using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>A parser of the user's own says with [Same] that its number has no unit yet, like one that was read.</summary>
public sealed class ParserTests
{
    [Fact]
    public Task ItsResultTakesTheUnitItMeets() => Analysis.CheckAsync("""
        sealed class Usd : Unit;
        sealed class Eur : Unit;

        class C
        {
            [Usd] decimal fee;
            [Eur] decimal tax;

            [return: Same] static decimal? Number(string s) => decimal.TryParse(s, out var value) ? value : null;

            [return: Same] static async Task<decimal> Later(string s) => await Task.FromResult(decimal.Parse(s));

            [return: Same] static decimal[] All(string[] texts) => texts.Select(decimal.Parse).ToArray();

            static bool TryDec(string s, [Same] out decimal value) => decimal.TryParse(s, out value);

            [Same] decimal Raw => decimal.Parse("1");

            async Task M(string s, string[] texts)
            {
                fee = Number(s) ?? 0;
                tax = Number(s) ?? 0;
                fee = await Later(s);
                fee = All(texts)[0];
                fee = Raw;
                tax = Raw;
                fee = texts.Select(text => Number(text) ?? 0).Max();
                fee = texts.Select(Number).Max() ?? 0;

                TryDec(s, out fee);
                if (TryDec(s, out var read))
                {
                    fee = read;
                    tax = read; // TU0001
                }

                var price = Number(s) * 100;
                fee = price ?? 0;
                tax = price ?? 0; // TU0001

                fee = Raw * Raw; // TU0002

                [return: Same] static decimal Local(string s) => decimal.Parse(s);
                fee = Local(s);
                tax = Local(s);
            }
        }
        """);

    [Fact]
    public Task InAParserTheReturnGivesALocalNoUnit() => Analysis.CheckAsync("""
        using System.Threading;

        sealed class Usd : Unit;

        [return: Same] delegate int Parser(string s);

        class C
        {
            [Usd] int count;

            [return: Same] static int Clamped(string s, int lowest) => int.TryParse(s, out var seen) && seen >= lowest ? seen : 0;

            [return: Same] static int Lowest(string s, int lowest) =>
                int.TryParse(s, out var seen) && seen >= lowest // TU0002
                    ? lowest
                    : 0;

            static bool TryClamped(string s, int lowest, [Same] out int value)
            {
                var found = int.TryParse(s, out var seen) && seen >= lowest;
                value = found ? seen : 0;
                return found;
            }

            [Same] int Stored { get; set; }

            int lowest;

            [Same] int Read
            {
                get
                {
                    var seen = int.Parse("1");
                    return seen >= lowest ? seen : 0;
                }
            }

            void Store(string s)
            {
                var seen = int.Parse(s);
                Stored = seen;
                if (seen >= lowest)
                {
                    Stored = 0;
                }
            }

            void Delegated(int lowest)
            {
                Parser parser = s => int.TryParse(s, out var seen) && seen >= lowest ? seen : 0;
                Parser block = s =>
                {
                    var seen = int.Parse(s);
                    return seen >= lowest ? seen : 0;
                };
                count = parser("1");
            }

            void Used(string s)
            {
                count = Clamped(s, 1);
                TryClamped(s, 1, out count);
                count = Read;
            }
        }
        """);

    [Fact]
    public Task OnlyWhatHasNoMeaningYetCanBeReturned() => Analysis.CheckAsync("""
        sealed class Usd : Unit;

        class C
        {
            const decimal Named = 2;

            [return: Same] static decimal Read(string s) => decimal.Parse(s);

            [return: Same] static decimal Again(string s) => Read(s) * 100;

            [return: Same] static decimal? Good(string s, bool flag)
            {
                if (flag)
                {
                    return 0;
                }

                var value = Read(s);
                return value < 0 ? null : Math.Abs(value);
            }

            [return: Same] static decimal Own(decimal own) => own; // TU0002

            [return: Same] static decimal Constant() => Named; // TU0002

            [return: Same] static int Counted(List<int> list) => list.Count; // TU0002

            [return: Same] static decimal Computed(string s) => Math.Round(Read(s), 2); // TU0002

            [return: Same] static decimal Known([Usd] decimal usd) => usd; // TU0001

            [return: Same] static decimal Said(decimal own) => own.As<Usd>(); // TU0001

            static void Written(string s, [Same] out decimal value, [Usd] decimal usd)
            {
                value = 0;
                value = usd; // TU0001
            }

            static void WrittenOwn([Same] out decimal value, decimal own) => value = own; // TU0002

            [Same] decimal Stored { get; set; }

            void Store([Usd] decimal usd, decimal own, string s)
            {
                Stored = Read(s);
                Stored = usd; // TU0001
                Stored = own; // TU0002
                Stored += usd; // TU0001
                (Stored, _) = (usd, 0); // TU0001
                var other = new C { Stored = usd }; // TU0001
            }
        }
        """);

    [Fact]
    public Task WithoutSameItStaysAnError() => Analysis.CheckAsync("""
        sealed class Usd : Unit;

        class C
        {
            [Usd] decimal fee;

            static decimal Number(string s) => decimal.Parse(s);

            decimal Raw => decimal.Parse("1");

            void M(string s)
            {
                fee = Number(s); // TU0002
                fee = Raw; // TU0002
            }
        }
        """);

    [Fact]
    public Task WithAFallbackWithoutAUnitItsResultHasNoneYet() => Analysis.CheckAsync("""
        using System.Globalization;

        sealed class Usd : Unit;
        sealed class Eur : Unit;

        class C
        {
            [Usd] decimal fee;
            [Eur] decimal tax;

            [return: Same] static decimal Value(string s) => decimal.Parse(s, CultureInfo.InvariantCulture);

            [return: Same] static decimal Number(string s, [Same] decimal fallback) =>
                decimal.TryParse(s, out var seen) ? seen : fallback;

            [return: Same] static (decimal, decimal) Pair([Same] decimal value) => (value, 0);

            void M(string s, [Usd] decimal usd, decimal own)
            {
                fee = Number(s, 5m);
                tax = Number(s, 0);
                fee = Number(s, Value(s));
                fee = Number(s, Number(s, 1));

                var literal = Number(s, 5m);
                fee = literal;
                tax = literal; // TU0001

                var read = Value(s);
                var either = Number(s, read);
                fee = either;
                tax = read; // TU0001

                fee = Number(s, usd);
                tax = Number(s, usd); // TU0001
                var said = Number(s, usd);
                tax = said; // TU0001

                fee = Number(s, own); // TU0002

                var pair = Pair(1);
                fee = pair.Item1; // TU0002
            }
        }
        """);

    [Fact]
    public Task WithSameParametersItStaysAsItWas() => Analysis.CheckAsync("""
        sealed class Usd : Unit;
        sealed class Eur : Unit;

        class C
        {
            [return: Same] static decimal Larger([Same] decimal a, [Same] decimal b) => a > b ? a : b;

            static void Halve([Same] decimal value, [Same] out decimal half) => half = value / 2;

            class Sizes
            {
                [return: Same] public virtual decimal Smaller([Same] decimal a, [Same] decimal b) => a < b ? a : b;
            }

            class Fixed : Sizes
            {
                public override decimal Smaller(decimal a, decimal b) => a;
            }

            void M([Usd] decimal usd, [Eur] decimal eur)
            {
                usd = Larger(usd, 1);
                eur = Larger(usd, 1); // TU0001
                Halve(usd, out var half); // TU0002
                usd = half; // TU0002
                eur = new Fixed().Smaller(1, 2); // TU0001
            }
        }
        """);

    [Fact]
    public Task APropertyThatKeepsNumbersIsNotOpen() => Analysis.CheckAsync("""
        sealed class Usd : Unit;
        sealed class Eur : Unit;

        record Level([Same] decimal Price);
        record Other([property: Same] decimal Price);

        class C
        {
            [Same] List<decimal> Kept { get; } = [];

            void M([Usd] decimal usd, [Eur] decimal eur)
            {
                eur = new Level(usd).Price; // TU0001
                eur = new Other(usd).Price; // TU0001
                Kept.Add(usd); // TU0001
            }
        }
        """);

    [Fact]
    public Task ATupleIsNotOpenBecauseItsElementsMayBeOfDifferentUnits() => Analysis.CheckAsync("""
        sealed class Usd : Unit;
        sealed class Eur : Unit;

        class C
        {
            [Usd] decimal fee;
            [Eur] decimal tax;

            [return: Same] static (decimal, decimal) Pair() => (0, 0);

            static void Out([Same] out (decimal, decimal) pair) => pair = (0, 0);

            void M()
            {
                (fee, tax) = Pair(); // TU0001
                Out(out var both);
                fee = both.Item1; // TU0002
            }
        }
        """);

    [Fact]
    public Task OnInterfacesOverridesAndDelegates() => Analysis.CheckAsync("""
        sealed class Usd : Unit;
        sealed class Eur : Unit;

        interface IReader
        {
            [return: Same] decimal Read(string s);
            bool Try(string s, [Same] out decimal value);
            [Same] decimal Raw { get; }
        }

        abstract class Base
        {
            [return: Same] public abstract decimal Read(string s);
        }

        class Reader : Base, IReader
        {
            public override decimal Read(string s) => decimal.Parse(s);

            public bool Try(string s, out decimal value) => decimal.TryParse(s, out value);

            public decimal Raw => 0;
        }

        class Wrong : Base
        {
            public override decimal Read(string s) => s.Length; // TU0002
        }

        [return: Same] delegate decimal Parser(string s);
        delegate bool TryParser(string s, [Same] out decimal value);

        class C
        {
            [Usd] decimal fee;
            [Eur] decimal tax;

            static decimal Plain(string s) => 1;

            [return: Same] static decimal Parsed(string s) => decimal.Parse(s);

            void Take(Parser parser) => tax = parser("1");

            void M(IReader reader, Reader direct, Base based, Parser parser, TryParser attempt, string s, [Usd] decimal usd)
            {
                fee = reader.Read(s);
                tax = reader.Read(s);
                fee = direct.Read(s);
                fee = based.Read(s);
                fee = reader.Raw;
                tax = direct.Raw;
                reader.Try(s, out fee);
                direct.Try(s, out tax);
                fee = parser(s);
                tax = parser(s);
                attempt(s, out fee);

                Take(decimal.Parse);
                Take(Parsed);
                Take(text => decimal.Parse(text));
                Take(Plain); // TU0002
                Take(text => usd); // TU0001
                Take(text =>
                {
                    return text.Length; // TU0002
                });
                Parser kept = Plain; // TU0002
            }
        }
        """);

    [Fact]
    public async Task ALambdaThatSaysSameItselfIsReportedOnce()
    {
        var all = await Analysis.DiagnoseAsync("""
            sealed class Usd : Unit;

            [return: Same] delegate decimal Parser(string s);

            class C
            {
                void M([Usd] decimal usd)
                {
                    Parser kept = [return: Same] (text) => usd;
                }
            }
            """);

        Assert.Equal("TU0001", Assert.Single(all).Id);
    }

    [Fact]
    public async Task InAReferencedAssembly()
    {
        var library = Analysis.Library("Json", """
            public static class Json
            {
                [return: Freprocom.TypedUnits.Same] public static decimal Number(string s) => decimal.Parse(s);

                public static bool TryNumber(string s, [Freprocom.TypedUnits.Same] out decimal value) => decimal.TryParse(s, out value);
            }
            """);
        await Analysis.CheckAsync(
            """
            sealed class Usd : Unit;

            class C
            {
                [Usd] decimal fee;

                void M(string s)
                {
                    fee = Json.Number(s);
                    Json.TryNumber(s, out fee);
                }
            }
            """,
            library);
    }

    [Fact]
    public Task StrictUnitsTakeSameAsDeclared() => Analysis.CheckAsync("""
        [assembly: StrictUnits]

        public class C
        {
            [return: Same] public static decimal Number(string s) => decimal.Parse(s);

            public static bool TryNumber(string s, [Same] out decimal value) => decimal.TryParse(s, out value);

            [Same] public decimal Raw => 0;
        }
        """);
}
