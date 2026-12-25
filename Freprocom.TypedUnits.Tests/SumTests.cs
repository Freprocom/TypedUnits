using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>Both sides of a sum or a difference have one unit, so a sum of numbers that have none yet has none yet.</summary>
public sealed class SumTests
{
    private const string Units = """
        using System.Globalization;
        using System.Threading;

        sealed class Gram : Unit;
        sealed class Litre : Unit;

        static class Read
        {
            [return: Same] public static decimal Value(string s) => decimal.Parse(s, CultureInfo.InvariantCulture);
        }

        """;

    /// <summary>The line numbers of expected diagnostics count the lines above the class too.</summary>
    private static Task CheckAsync(string source) => Analysis.CheckAsync(Units + source);

    [Fact]
    public Task SumsAndDifferencesStayOpen() => CheckAsync("""
        class C
        {
            [Gram] decimal held;
            [Litre] decimal litres;
            [Gram] int count;

            bool Full([Gram] decimal filled, string s)
            {
                var edge = Read.Value(s);
                return filled <= 1m - edge;
            }

            void Operators(string a, string b)
            {
                held = Read.Value(a) + Read.Value(b);
                held = Read.Value(a) - Read.Value(b);
                held = Read.Value(a) + 1;
                litres = 1 - Read.Value(a);
                held = decimal.Parse(a) + Read.Value(b) - decimal.Parse(b) + 2;
            }

            void Loops(string[] rows)
            {
                var all = 0m;
                foreach (var row in rows)
                {
                    all += Read.Value(row);
                }

                held = all;
                litres = all; // TU0001

                var more = 0m;
                foreach (var row in rows)
                {
                    more = more + Read.Value(row);
                }

                held = more;
                litres = more; // TU0001

                var less = 0m;
                foreach (var row in rows)
                {
                    less -= Read.Value(row);
                }

                held = less;
            }

            void Steps(string a)
            {
                var stepped = Read.Value(a);
                stepped++;
                --stepped;
                held = stepped++;
                held = stepped;
                litres = stepped; // TU0001

                var counted = int.Parse(a);
                counted++;
                count = ++counted;
                count = counted;

                var offset = Read.Value(a);
                offset += 1;
                held = offset;

                var list = new[] { int.Parse(a) };
                list[0] += 1;
                count = list[0];

                var atomic = int.Parse(a);
                Interlocked.Add(ref atomic, 1);
                count = atomic;
            }

            void Aggregates(string[] rows)
            {
                held = rows.Sum(Read.Value);
                held = rows.Select(Read.Value).Sum();
                held = rows.Sum(row => Read.Value(row));
                held = rows.Average(Read.Value);
                held = rows.Min(Read.Value);
                litres = rows.Max(Read.Value);

                var list = rows.Select(Read.Value).ToList();
                held = list.Sum();
                litres = list.Average(); // TU0001
            }
        }
        """);

    [Fact]
    public Task RunningChoicesStayOpen() => CheckAsync("""
        class C
        {
            [Gram] decimal held;
            [Litre] decimal litres;

            void Loops(string[] rows, bool flag)
            {
                var max = 0m;
                foreach (var row in rows)
                {
                    max = Math.Max(max, Read.Value(row));
                }

                held = max;
                litres = max; // TU0001

                var min = 0m;
                foreach (var row in rows)
                {
                    min = Math.Min(Read.Value(row), min);
                }

                held = min;

                var pick = 0m;
                var other = 0m;
                var coalesced = 0m;
                var switched = 0m;
                decimal? maybe = null;
                foreach (var row in rows)
                {
                    pick = flag ? Read.Value(row) : pick;
                    other = flag ? other : Read.Value(row);
                    maybe = maybe ?? Read.Value(row);
                    coalesced = maybe ?? coalesced;
                    switched = flag switch { true => Read.Value(row), _ => switched };
                }

                held = pick;
                held = other;
                held = maybe.Value;
                held = coalesced;
                held = switched;
                litres = pick; // TU0001
            }

            void WithANumberOfItsOwn(string[] rows, decimal own)
            {
                var max = own;
                foreach (var row in rows)
                {
                    max = Math.Max(max, Read.Value(row));
                }

                held = max; // TU0002
            }

            void WithAUnit(string[] rows)
            {
                var max = 0m;
                foreach (var row in rows)
                {
                    max = Math.Max(max, litres);
                    max = Math.Max(max, Read.Value(row));
                }

                held = max; // TU0001
            }
        }
        """);

    [Fact]
    public Task EveryLocalInASumTakesTheUnit() => CheckAsync("""
        class C
        {
            [Gram] decimal held;
            [Litre] decimal litres;

            void Both(string a, string b)
            {
                var first = Read.Value(a);
                var second = Read.Value(b);
                held = first + second;
                litres = first; // TU0001
                litres = second; // TU0001
            }

            void Through(string a, string b)
            {
                var first = Read.Value(a);
                var second = Read.Value(b);
                var sum = first - second;
                held = sum;
                litres = first; // TU0001
                litres = second; // TU0001
            }

            void Added(string a, string b)
            {
                var total = Read.Value(a);
                var one = Read.Value(b);
                total += one;
                held = total;
                litres = one; // TU0001
            }

            void Different(string a, string b)
            {
                var grams = Read.Value(a);
                var volume = Read.Value(b);
                held = grams;
                litres = volume;
                var mixed = grams + volume; // TU0001
            }

            void OneHasAUnit(string a)
            {
                var read = Read.Value(a);
                var sum = read + held;
                litres = read; // TU0001
            }
        }
        """);

    [Fact]
    public Task NoUnitComesOutOfOtherArithmetic() => CheckAsync("""
        class C
        {
            [Gram] decimal held;

            void M(string a, string b, decimal own)
            {
                held = Read.Value(a) * Read.Value(b); // TU0002
                held = Read.Value(a) / Read.Value(b); // TU0002
                held = Read.Value(a) * Read.Value(b) + Read.Value(a); // TU0002
                held = Read.Value(a) % 10; // TU0002
                held = Read.Value(a) + own; // TU0002
                held = own - Read.Value(a); // TU0002

                var mine = own;
                mine += Read.Value(a);
                held = mine; // TU0002

                var added = Read.Value(a);
                added += own;
                held = added; // TU0002

                var later = 0m;
                later = later + Read.Value(a);
                later = later + own;
                held = later; // TU0002

                var product = 0m;
                product += Read.Value(a) * Read.Value(b);
                held = product; // TU0002
            }
        }
        """);

    [Fact]
    public Task ASumOfNumbersReadAsFloatingOnesIsNotExact() => CheckAsync("""
        [Exact] sealed class Usd : Unit;

        class C
        {
            [Usd] decimal fee;

            void M(string a, string[] rows)
            {
                fee = (decimal)(double.Parse(a) + double.Parse(a)); // TU0008
                fee = (decimal)rows.Sum(double.Parse); // TU0008
                fee = (decimal)rows.Average(int.Parse); // TU0008
                fee = rows.Average(decimal.Parse);
            }
        }
        """);
}
