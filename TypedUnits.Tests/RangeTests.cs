using System.Globalization;
using Xunit;

namespace TypedUnits.Tests;

/// <summary>A constant outside the range of a unit can't meet a number of that unit.</summary>
public sealed class RangeTests
{
    private const string Units = """
        [InRange(-1, 1)] sealed class Mcc<T> : Unit;
        [InRange(0, double.PositiveInfinity)] sealed class Size : Unit;
        [InRange(0, 100)] sealed class Speed : Per<Metre, Second>;
        sealed class Weighted;

        """;

    [Fact]
    public Task ConstantsAreHeldAgainstDeclarations() => Analysis.CheckAsync(Units + """
        class C
        {
            const double Sentinel = -2.0;
            const int Two = 1 + 1;

            [Mcc<Weighted>] double best = -2.0; // TU0006
            [Mcc<Weighted>] double lowest = -1;
            [Mcc<Weighted>] double Highest { get; } = 1.5; // TU0006
            [Mcc<Weighted>] double[] scores = [-1, 0, 1];
            [Mcc<Weighted>] double[] sentinels = [0, -2]; // TU0006
            [Mcc<Weighted>] (double, double) pair = (0, 2); // TU0006
            [Size] long size = -1; // TU0006
            [Size] double open = double.MaxValue;

            static void Take([Mcc<Weighted>] double score = 0) { }
            static void Wrong([Mcc<Weighted>] double score = 2) { } // TU0006
            static void TakeAll([Mcc<Weighted>] params double[] scores) { }
            static void Same([Same] double left, [Same] double right) { }

            [return: Mcc<Weighted>]
            static double None(bool flag)
            {
                if (flag)
                {
                    return double.NaN; // TU0006
                }

                return 1.0 / 2;
            }

            void M([Mcc<Weighted>] double score, bool flag)
            {
                const double local = 3;
                score = Sentinel; // TU0006
                score = Two; // TU0006
                score = local; // TU0006
                score = 0.5;
                score = flag ? -2.0 : 0.5; // TU0006
                score = flag ? Sentinel : score; // TU0006
                score = flag switch { true => 2, _ => 0 }; // TU0006
                score = flag switch { true => 2, _ => score }; // TU0006
                Take(-1);
                Take();
                Take(2); // TU0006
                TakeAll(0, 1.5); // TU0006
                Same(score, -2); // TU0006
                Same(score, 1);
                double? maybe = score;
                score = maybe ?? -2; // TU0006
                pair = (score, -5); // TU0006
                scores[0] = -2; // TU0006
                var list = new List<double> { score };
                list.Add(-2); // TU0006
            }
        }
        """);

    [Fact]
    public Task ConstantsAreHeldAgainstComparisonsAndPatterns() => Analysis.CheckAsync(Units + """
        class C
        {
            void M([Mcc<Weighted>] double score, [Mcc<Weighted>] double[] scores, [Mcc<Weighted>] int step)
            {
                _ = score > 1.5; // TU0006
                _ = -2.0 < score; // TU0006
                _ = score == double.NaN; // TU0006
                _ = score.Equals(2.0); // TU0006
                _ = score.CompareTo(1.0);
                _ = (score, score) == (0, 3); // TU0006
                _ = score is > 2; // TU0006
                _ = score is -1 or 1;
                _ = score is 5; // TU0006
                _ = score switch
                {
                    < -3 => 0, // TU0006
                    > 0.5 => 1,
                    _ => 2,
                };
                switch (score)
                {
                    case 7: // TU0006
                        break;
                    case 8.0: // TU0006
                        break;
                }

                switch (step)
                {
                    case 9: // TU0006
                        break;
                }

                _ = Math.Max(score, -2.0); // TU0006
                _ = Math.Min(2, score); // TU0006
                _ = Math.Clamp(score, -1, 1);
                _ = Math.Clamp(score, -1, 5); // TU0006
                _ = double.Max(score, 4); // TU0006
                _ = scores.First() > 2; // TU0006
                _ = scores.Last() > 2; // TU0006
                _ = scores.ElementAt(0) > 2; // TU0006
                _ = scores.Average() > 2; // TU0006
                _ = scores.Max() > 2; // TU0006
                _ = scores.Max(x => x) > 2; // TU0006
                _ = scores.Where(x => x > 0).ToList()[0] > 2; // TU0006
                _ = scores.Any(x => x > 2); // TU0006
                foreach (var one in scores)
                {
                    _ = one > 2; // TU0006
                    _ = (float)one > 2; // TU0006
                }

                var copy = scores[0];
                _ = copy > 2; // TU0006
                _ = score.As<Mcc<Weighted>>() > 2; // TU0006
                _ = (-2.0).As<Mcc<Weighted>>(); // TU0006
                _ = 0.5.As<Mcc<Weighted>>();
            }
        }
        """);

    [Fact]
    public Task ALocalHasTheRangeOfWhatIsWrittenToIt() => Analysis.CheckAsync(Units + """
        class C
        {
            void M([Mcc<Weighted>] double[] scores, [Mcc<Weighted>] double score)
            {
                var best = -2.0; // TU0006
                foreach (var m in scores)
                {
                    if (m > best)
                    {
                        best = m;
                    }
                }

                var start = -1.0;
                start = score;

                var total = 0.0;
                foreach (var m in scores)
                {
                    total += m;
                }

                _ = total > 1.5;

                var changed = score;
                changed += score;
                _ = changed > 1.5;

                var scaled = score;
                scaled *= 3;
                _ = scaled > 1.5;

                var counted = score;
                counted++;
                _ = counted > 1.5;

                var either = score;
                either = score + score;
                _ = either > 1.5;

                var summed = -2.0;
                summed = score + score;

                var tuple = (Low: score, High: score);
                tuple = (score, score + score);
                _ = tuple.Low > 2; // TU0006
                _ = tuple.High > 2;
            }
        }
        """);

    [Fact]
    public Task ArithmeticDropsTheRange() => Analysis.CheckAsync(Units + """
        class C
        {
            static T Add<T>(T left, T right) where T : System.Numerics.INumber<T> => left + right;
            static void Both([Same] double left, [Same] double right) { }

            void M([Mcc<Weighted>] double a, [Mcc<Weighted>] double b, [Mcc<Weighted>] double[] scores, bool flag)
            {
                _ = a + b > 1.5;
                _ = a - b < -1.5;
                _ = -a > 1.5;
                _ = a * 2 > 1.5;
                _ = a / 2 > 1.5;
                _ = a % b > 1.5;
                _ = Math.Abs(a) > 1.5;
                _ = Math.Round(a) > 1.5;
                _ = scores.Sum() > 1.5;
                _ = scores.Sum(x => x) > 1.5;
                _ = scores.Aggregate((x, y) => x + y) > 1.5;
                _ = scores.Aggregate(0.0, (x, y) => x + y) > 1.5;
                _ = Add(a, 2.0) > 1.5;
                _ = Math.Sqrt(a * b) > 1.5;
                _ = (flag ? a : a + b) > 1.5;
                _ = Math.Max(a, a + b) > 1.5;
                a += 2;
                a = b + 2;
                for (var i = 0; i < a; i++)
                {
                }
            }
        }
        """);

    [Fact]
    public Task ANamedDerivedUnitHasItsRangeByItsName() => Analysis.CheckAsync(Units + """
        class C
        {
            void M([Speed] double speed, [Per<Metre, Second>] double free, [Metre] double m, [Second] double s)
            {
                _ = speed > 200; // TU0006
                _ = free > 200;
                _ = m / s > 200;
                free = speed;
                speed = free;
                _ = (m > 0 ? speed : free) > 200;
                speed = -1; // TU0006
                free = -1;
            }
        }
        """);

    [Fact]
    public async Task ARangeWithNothingInItIsReportedOnItsClass()
    {
        const string source = """
            [InRange(1, -1)] sealed class Mcc<T> : Unit; // TU0007
            [InRange(1, 1)] sealed class One : Unit;

            class C
            {
                [Mcc<Row>] double score = 0;
                [One] double one = 1;
            }
            """;
        await Analysis.CheckAsync(source);
        var diagnostic = Assert.Single(await Analysis.DiagnoseAsync(source));
        Assert.Equal("Mcc<T> goes from 1 to -1, which holds no value", diagnostic.GetMessage(CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task TheMessageNamesTheRangeAndItsClass()
    {
        var diagnostic = Assert.Single(await Analysis.DiagnoseAsync("""
            [InRange(-1, 1)] sealed class Mcc<T> : Unit;
            class C
            {
                [Mcc<Row>] double score = -2.0;
            }
            """));

        Assert.Equal(
            "-2.0 is outside Mcc<Row>, which goes from -1 to 1 (Test.cs:1)",
            diagnostic.GetMessage(CultureInfo.InvariantCulture));
        Assert.Equal("-2.0", diagnostic.Location.SourceTree!.ToString().Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length));
    }

    [Fact]
    public Task ARangeOfAnotherAssemblyHolds() => Analysis.CheckAsync(
        """
        class C
        {
            void M(Scored scored)
            {
                _ = scored.Value > 2; // TU0006
                _ = 0.5.As<Score>() > -2; // TU0006
            }
        }
        """,
        Analysis.Library("Scores", """
            [TypedUnits.InRange(-1, 1)] public sealed class Score : TypedUnits.Unit;

            public sealed class Scored
            {
                [Score] public double Value;
            }
            """));

    [Fact]
    public Task AGenericMethodOfTheUsersChoosesUnlessItCanCompute() => Analysis.CheckAsync(Units + """
        interface IMine<T> : System.Numerics.IAdditionOperators<T, T, T> where T : IMine<T>;

        class Box<T>(T held)
        {
            public T Held { get; set; } = held;
            public T Get() => Held;
        }

        static class Pure
        {
            public static T Pick<T>(bool first, T a, T b) => first ? a : b;
            public static Box<T> Boxed<T>(T held) => new(held);
            public static T Direct<T>(T a, T b) where T : System.Numerics.INumber<T> => a + b;
            public static T Through<T>(T a, T b) where T : System.Numerics.INumber<T>, IComparable<T> => a + b;
            public static T Parameter<T, U>(T a, T b) where T : U where U : System.Numerics.INumber<U> => a;
        }

        static class Inherited
        {
            public static T Sum<T>(T a, T b) where T : IMine<T> => a + b;
        }

        struct Sized : IMine<Sized>
        {
            public static Sized operator +(Sized a, Sized b) => a;
        }

        class C
        {
            void M([Mcc<Weighted>] double score, [Size] double size, bool first)
            {
                var picked = Pure.Pick(first, score, score);
                picked = -2; // TU0006
                var held = Pure.Pick(first, score, -2); // TU0006
                Func<bool, double, double, double> passed = Pure.Pick<double>;

                var made = new Box<double>(score);
                made.Held = -2; // TU0006
                var got = made.Get();
                got = -2; // TU0006
                var boxed = Pure.Boxed(score);
                boxed.Held = -2; // TU0006

                var direct = Pure.Direct(score, score);
                direct = -2;
                var through = Pure.Through(score, score);
                through = -2;
                var parameter = Pure.Parameter<double, double>(score, score);
                parameter = -2;
                var constant = Pure.Direct(score, -2);
            }
        }
        """);
}
