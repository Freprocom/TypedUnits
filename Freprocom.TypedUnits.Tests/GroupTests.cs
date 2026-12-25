using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>Tuples and anonymous types keep a unit for each of their elements.</summary>
public sealed class GroupTests
{
    [Fact]
    public Task TupleElementsKeepTheirUnits() => Analysis.CheckAsync("""
        class C
        {
            static void Take([Metre] double metres) { }

            void M([Metre] double m, [Second] double s)
            {
                var pair = (m, s);
                Take(pair.Item1);
                Take(pair.Item2); // TU0001
                var named = (Length: m, Time: s);
                Take(named.Length);
                Take(named.Time); // TU0001
                var (length, time) = pair;
                Take(length);
                Take(time); // TU0001
                Take((0, m).Item2 + named.Item1);
                (double, double) declared = (m, m);
                Take(declared.Item1);
            }
        }
        """);

    [Fact]
    public Task AnonymousPropertiesKeepTheirUnits() => Analysis.CheckAsync("""
        class C
        {
            static void Take([Metre] double metres) { }

            void M([Metre] double m, [Second] double s)
            {
                var both = new { Length = m, Time = s };
                Take(both.Length);
                Take(both.Time); // TU0001
            }
        }
        """);

    [Fact]
    public Task GroupsPassThroughSelect() => Analysis.CheckAsync("""
        record Trip([Metre] double Length, [Second] double Time);

        class C
        {
            static void Take([Metre] double metres) { }

            void M(List<Trip> trips)
            {
                var tuples = trips.Select(trip => (trip.Length, trip.Time)).ToList();
                Take(tuples[0].Length);
                Take(tuples.First().Time); // TU0001
                foreach (var (length, time) in tuples)
                {
                    Take(length);
                    Take(time); // TU0001
                }

                var named = trips.Select(trip => new { trip.Length, trip.Time }).Where(x => x.Length > 0).ToArray();
                Take(named.Sum(x => x.Length));
                Take(named[0].Time); // TU0001
            }
        }
        """);
}
