using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>Operators and the expressions that need several values to have one unit.</summary>
public sealed class OperatorTests
{
    [Fact]
    public Task Arithmetic() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] double m, [Second] double s, [Metre] int n, [Metre] decimal d, [Second] decimal e, double p)
            {
                _ = m + m - n % 3 + 1;
                _ = d + d * 2 - d;
                _ = -m + +m;
                _ = m + s; // TU0001
                _ = m - s; // TU0001
                _ = m % s; // TU0001
                _ = d + e; // TU0001
                _ = m + p; // TU0002
                _ = p - m; // TU0002
                _ = n & 3;
                _ = n | (int)s; // TU0001
                _ = n ^ (int)p; // TU0002
                _ = (n << 2) + n;
                _ = (n >> (int)s) + n;
            }
        }
        """);

    [Fact]
    public Task Comparisons() => Analysis.CheckAsync("""
        class C
        {
            [Metre] const double Limit = 10;
            [Second] const double Wait = 5;

            void M([Metre] double m, [Second] double s, double p, [Metre] double? maybe, [Metre] double[]? all)
            {
                _ = m < 1 && m >= 0 && maybe == null && all != null;
                _ = m > Limit || (m, 1) == (m, 1);
                _ = m < s; // TU0001
                _ = m <= s; // TU0001
                _ = m > s; // TU0001
                _ = m >= s; // TU0001
                _ = m == p; // TU0002
                _ = m != s; // TU0001
                _ = (m, m) == (m, s); // TU0001
                _ = m is > Limit;
                _ = m is > Wait; // TU0001
                switch (m)
                {
                    case Limit:
                        break;
                    case Wait: // TU0001
                        break;
                }
            }
        }
        """);

    [Fact]
    public Task PerAndTimesAlgebra() => Analysis.CheckAsync("""
        class C
        {
            [Per<Metre, Kilometre>] const double MetresPerKilometre = 1000;

            void M([Metre] double m, [Second] double s, [Kilometre] double km, [Times<Metre, Metre>] double area)
            {
                m = km * MetresPerKilometre;
                m = km; // TU0001
                km = m / MetresPerKilometre;
                area = m * m;
                m = area / m;
                area = m; // TU0001
                var speed = m / s;
                m = speed * s;
                s = m / speed;
                speed = m * s; // TU0001
                double ratio = m / m;
                m = ratio; // TU0002
            }
        }
        """);

    [Fact]
    public Task NamedDerivedUnit() => Analysis.CheckAsync("""
        class C
        {
            [MetresPerSecond] double speed;

            void M([Metre] double m, [Second] double s, [Per<Metre, Second>] double other)
            {
                speed = m / s;
                speed = other;
                m = speed * s;
                speed = m * s; // TU0001
            }
        }
        """);

    [Fact]
    public Task ConditionalCoalesceAndSwitch() => Analysis.CheckAsync("""
        class C
        {
            void M(bool b, int k, [Metre] double m, [Second] double s, [Metre] double? maybe, double p)
            {
                m = b ? m : 0;
                m = maybe ?? 0;
                m = maybe ?? throw new Exception();
                m = k switch { 0 => 0, 1 => m, _ => maybe ?? m };
                _ = b ? m : s; // TU0001
                _ = b ? p : m; // TU0002
                _ = maybe ?? s; // TU0001
                _ = k switch { 0 => m, _ => s }; // TU0001
                maybe ??= m;
                maybe ??= s; // TU0001
            }
        }
        """);

    [Fact]
    public Task CompoundAssignments() => Analysis.CheckAsync("""
        class C
        {
            [Metre] double total;
            double free;

            void M([Metre] double m, [Second] double s, double p)
            {
                total += m;
                total -= 1;
                total %= m;
                total *= 2;
                total /= p;
                total += s; // TU0001
                total -= p; // TU0002
                total *= s; // TU0001
                total /= m; // TU0001
                free += m; // TU0002
                free *= s; // TU0002
            }
        }
        """);

    [Fact]
    public Task StringsAreNotChecked() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] double m, [Second] double s, string text)
            {
                _ = $"{m} {s} {m + 1}";
                text = "length " + m + " time " + s;
                text += m;
                text += s;
                _ = text == null;
            }
        }
        """);

    [Fact]
    public Task BoxedNumbersHaveNoUnit() => Analysis.CheckAsync("""
        class C
        {
            void M<T>([Metre] double m, [Second] double s, [Metre] double[] lengths, T other)
            {
                _ = string.Format("{0} {1} {2} {3}", m, s, m, s);
                _ = new object[] { m, s, "text" };
                object[] listed = [m, s];
                IComparable[] compared = [m, s];
                IFormattable[] formatted = [m, 1, s];
                _ = m.Equals((object)s);
                double? maybe = m;
                IEnumerable<double> all = lengths;
                s = all.First(); // TU0001
                s = maybe.Value; // TU0001
                _ = new[] { m, s }; // TU0001
            }
        }
        """);

    [Fact]
    public Task SumOfTenThousandTerms() => Analysis.CheckAsync(
        "class C\n{\n    double M([Metre] double m, [Second] double s) => "
        + string.Join(" + ", Enumerable.Repeat("m", 10_000)) + " + s; // TU0001\n}\n");
}
