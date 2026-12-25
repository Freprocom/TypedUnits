using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>Calls whose unit follows from their arguments or receiver.</summary>
public sealed class CallTests
{
    [Fact]
    public Task Same() => Analysis.CheckAsync("""
        class C
        {
            [return: Same] static double Larger([Same] double a, [Same] double b) => a > b ? a : b;

            static double Ratio([Same] int tp, [Same] int fn)
            {
                var product = (double)tp * fn - (double)fn * fn;
                return product / Math.Sqrt((double)(tp + fn) * (tp + fn) * (tp + fn) * (tp + fn));
            }

            [return: Same] static double Wrong([Same] double a) => a * a; // TU0001

            static void All([Same] params double[] values) { }

            void M([Metre] double m, [Second] double s, double p, [Count<Row>] int rows, [Count<Trade>] int trades)
            {
                m = Larger(m, 2);
                s = Larger(m, m); // TU0001
                _ = Larger(1, 2);
                _ = Larger(p, p);
                _ = Larger(m, s); // TU0001
                _ = Larger(p, m); // TU0002
                _ = Ratio(rows, rows);
                _ = Ratio(rows, trades); // TU0001
                All(m, 1, m);
                All(m, s); // TU0001
            }
        }
        """);

    [Fact]
    public Task As() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] double m, [Second] double s, double p, int count)
            {
                m = p.As<Metre>();
                m = m.As<Metre>();
                _ = count.As<Count<Row>>() + 1;
                s = p.As<Metre>(); // TU0001
                _ = s.As<Metre>(); // TU0005
            }
        }
        """);

    [Fact]
    public void AsReturnsTheSameValue()
    {
        Assert.Equal((sbyte)-3, ((sbyte)-3).As<Unit>());
        Assert.Equal((byte)3, ((byte)3).As<Unit>());
        Assert.Equal((short)-3, ((short)-3).As<Unit>());
        Assert.Equal((ushort)3, ((ushort)3).As<Unit>());
        Assert.Equal(-3, (-3).As<Unit>());
        Assert.Equal(3u, 3u.As<Unit>());
        Assert.Equal(-3L, (-3L).As<Unit>());
        Assert.Equal(3UL, 3UL.As<Unit>());
        Assert.Equal(float.NaN, float.NaN.As<Unit>());
        Assert.Equal(double.Epsilon, double.Epsilon.As<Unit>());
        Assert.Equal(decimal.MaxValue, decimal.MaxValue.As<Unit>());
    }

    [Fact]
    public Task MathRules() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] double m, [Second] double s, [Metre] float f, [Metre] int n, double p)
            {
                m = Math.Abs(m) + Math.Min(m, 1) + Math.Max(m, m) + Math.Clamp(m, 0, m);
                m = Math.Round(m, 2) + Math.Round(m, MidpointRounding.ToEven) + Math.Floor(m) + Math.Ceiling(m) + Math.Truncate(m);
                n = int.Abs(n);
                f = MathF.Abs(f);
                m = double.Max(m, m);
                m = Math.Sqrt(m * m);
                s = Math.Sqrt(m * m); // TU0001
                _ = Math.Sqrt(m) + p;
                _ = Math.Min(m, s); // TU0001
                _ = Math.Clamp(m, p, 1); // TU0002
                s = Math.Abs(m); // TU0001
            }
        }
        """);

    [Fact]
    public Task LinqRules() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] double[] l, [Metre] double m, [Second] double s)
            {
                m = l.Sum() + l.Min() + l.Max() + l.Average();
                m = l.First() + l.Last(x => true) + l.Single() + l.ElementAt(0);
                m = l.Where(x => true).Skip(1).Take(2).Order().OrderDescending().Reverse().ToArray()[0];
                m = l.ToList()[0];
                s = l.Sum(); // TU0001
                s = l.Where(x => true).First(); // TU0001
                s = l.ToList()[0]; // TU0001
                s = l.Sum(x => x); // TU0001
            }
        }
        """);
}
