using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>Generic calls carry the units of their arguments through their type parameters.</summary>
public sealed class GenericTests
{
    [Fact]
    public Task LambdaParametersTakeTheElementsUnit() => Analysis.CheckAsync("""
        record Item([Metre] double Length, [Second] double Time, string Name);

        class C
        {
            void M([Metre] double[] metres, [Metre] double limit, [Second] double s, List<Item> items)
            {
                _ = metres.Where(x => x > limit).ToArray();
                _ = metres.Where(x => x > s); // TU0001
                _ = metres.Count(x => x == limit);
                _ = metres.Any(x => x > s); // TU0001
                var seconds = new[] { s, s };
                _ = seconds.Select((x, index) => x + s + index * s);
                _ = items.Where(item => item.Length > limit).Select(item => item.Name);
                _ = items.OrderBy(item => item.Time).First().Time + s;
                Func<double, double> twice = x => x * 2;
                _ = new[] { 1.0, 2.0 }.Where(x => x > limit);
            }
        }
        """);

    [Fact]
    public Task LambdaResults() => Analysis.CheckAsync("""
        record Item([Metre] double Length);

        class C
        {
            void M([Metre] double[] metres, [Second] double s, [Metre] double m, List<Item> items)
            {
                var speeds = metres.Select(x => x / s).ToList();
                s = speeds[0]; // TU0001
                s = items.Sum(item => item.Length); // TU0001
                m = items.Max(item => item.Length) + metres.Sum(x => x) + metres.Average(x => x * 2) + metres.Min();
                s = metres.Sum(x => x / s); // TU0001
                _ = metres.Select(x => { if (x > m) { return x; } return m; }).First() + m;
                _ = metres.Select(x => s).First() + m; // TU0001
            }
        }
        """);

    [Fact]
    public Task SourcesOfOneTypeParameterFit() => Analysis.CheckAsync("""
        class C
        {
            static T Either<T>(bool first, T a, T b) => first ? a : b;

            void M([Metre] double[] metres, [Second] double[] seconds, [Metre] double m, [Second] double s, double p)
            {
                _ = metres.Concat(seconds); // TU0001
                _ = metres.Append(s); // TU0001
                _ = metres.Append(p); // TU0002
                _ = metres.Contains(s); // TU0001
                m = Either(true, m, 0);
                s = Either(true, m, m); // TU0001
                _ = Either(true, m, s); // TU0001
                _ = Either("a" == "b", "a", "b");
            }
        }
        """);

    [Fact]
    public Task CreationsAndFactories() => Analysis.CheckAsync("""
        class C
        {
            static void Take([Metre] List<double> list) { }
            static void TakeAll([Metre] double[] array) { }

            void M([Metre] List<double> source, [Second] List<double> times, [Metre] double m, [Second] double s, int n)
            {
                Take(new List<double>(source));
                Take(new List<double>(n));
                Take(new List<double>(times)); // TU0001
                TakeAll(Array.Empty<double>());
                TakeAll(Enumerable.Repeat(m, n).ToArray());
                TakeAll(Enumerable.Repeat(s, n).ToArray()); // TU0001
                _ = new List<double>(source) { s }; // TU0001
                var copy = new List<double>(times);
                m = copy[0]; // TU0001
                _ = source.Zip(times, (a, b) => a / b).First() * s + m;
                _ = source.Zip(times, (a, b) => a + b); // TU0001
                m = source.Aggregate((a, b) => a + b);
                s = source.Aggregate((a, b) => a + b); // TU0001
                m = source.Aggregate(0.0, (total, x) => total + x);
                s = source.Aggregate(0.0, (total, x) => total + x); // TU0001
                m = new double?(m).Value;
                _ = new KeyValuePair<int, double>(n, m).Value + m;
            }
        }
        """);

    [Fact]
    public Task MembersOfGenericTypes() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] List<double> metres, [Metre] double m, [Second] double s)
            {
                metres.AddRange(new[] { m });
                metres.AddRange(new[] { s }); // TU0001
                _ = metres.FindAll(x => x > s); // TU0001
                _ = metres.FindAll(x => x > m).ToArray()[0] + m;
                _ = metres.ConvertAll(x => x / s)[0] * s + m;
                metres.ForEach(x => m = x);
                metres.ForEach(x => s = x); // TU0001
                _ = metres.GetRange(0, 1)[0] + s; // TU0001
            }
        }
        """);

    [Fact]
    public Task QueriesAreTheCallsTheyStandFor() => Analysis.CheckAsync("""
        record Trip([Metre] double Length);

        class C
        {
            void M(List<Trip> trips, [Metre] double m, [Second] double s)
            {
                var lengths = from trip in trips where trip.Length > m select trip.Length;
                m = lengths.First();
                s = lengths.First(); // TU0001
                _ = from trip in trips where trip.Length > s select trip; // TU0001
            }
        }
        """);

    [Fact]
    public Task ConstraintThatIsSubstitutedWithAnArray() => Analysis.CheckAsync("""
        abstract class B<T>
        {
            public abstract U M<U>(U u) where U : T;
        }

        sealed class D : B<int[]>
        {
            public override U M<U>(U u) => u;
        }

        class C
        {
            void N([Metre] int[] metres, [Second] int[] seconds, [Metre] int m)
            {
                m = new D().M(metres)[0];
                m = new D().M(seconds)[0]; // TU0001
            }
        }
        """);

    [Fact]
    public Task FieldsOfGenericObjectsHaveTheObjectsUnit() => Analysis.CheckAsync("""
        [InRange(0, 100)] sealed class Percent : Unit;

        class Box<T>
        {
            public T Held = default!;
            public T[] Many = [];
            public int Count;
            [Second] public T Time = default!;

            public Box() { }

            public Box(T held) => Held = held;
        }

        class C
        {
            static void Take([Metre] int metres) { }

            void M([Percent] int share, [Metre] Box<int> metres, [Percent] Box<int> shares, Box<int> plain, [Metre] int m)
            {
                var made = new Box<int>(share);
                made.Held = 50;
                made.Held = -2; // TU0006
                shares.Held = 101; // TU0006
                shares.Many[0] = 102; // TU0006
                Take(metres.Held);
                Take(metres.Many[0]);
                Take(shares.Held); // TU0001
                Take(metres.Time); // TU0001
                Take(metres.Count); // TU0002
                Take(plain.Held); // TU0002
                metres.Held = m;
                metres.Held = share; // TU0001
                Box<int>? none = metres;
                Take(none?.Held ?? 0);
                m = metres.Held + 1;
            }
        }
        """);
}
