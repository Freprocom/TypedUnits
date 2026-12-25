using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>Locals have no declared unit and take one from what is written to them.</summary>
public sealed class LocalTests
{
    [Fact]
    public Task UnitThroughTwoOtherLocals() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] double m, [Second] double s)
            {
                var first = m;
                var second = first;
                var third = second * 2;
                m = third;
                s = third; // TU0001
            }
        }
        """);

    [Fact]
    public Task UnitTakenLaterInALoop() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] double m, [Second] double s)
            {
                var sum = 0.0;
                var copy = sum;
                for (var i = 0; i < 3; i++)
                {
                    sum += m;
                }

                m = copy;
                s = sum; // TU0001
            }
        }
        """);

    [Fact]
    public Task CounterPassedOn() => Analysis.CheckAsync("""
        class C
        {
            static void Take([Count<Row>] int rows) { }

            void M()
            {
                int hits = 0;
                hits++;
                Take(hits); // TU0002
                Take(hits.As<Count<Row>>());
            }
        }
        """);

    [Fact]
    public Task ConstantsAndLiterals() => Analysis.CheckAsync("""
        class C
        {
            const double Local = 4;
            static void Take([Metre] double metres) { }

            void M()
            {
                const double inside = 2;
                var copy = inside + Local;
                Take(1);
                Take(Local * inside); // TU0002
                Take(double.MaxValue);
                Take(default);
                Take(copy); // TU0002
            }
        }
        """);

    [Fact]
    public Task ForVariable() => Analysis.CheckAsync("""
        class C
        {
            static void TakeRow([Count<Row>] int row) { }
            static void TakeTrade([Count<Trade>] int trade) { }

            void M([Count<Row>] int rows)
            {
                for (var i = 0; i < rows; i++)
                {
                    TakeRow(i);
                    TakeTrade(i); // TU0001
                }

                for (int j = 0; rows > j; j++)
                {
                    TakeTrade(j); // TU0001
                }
            }
        }
        """);

    [Fact]
    public Task ForEach() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] double[] lengths, [Metre] List<double> more, [Second] double s, [Metre] double m)
            {
                foreach (var length in lengths)
                {
                    m = length;
                    s = length; // TU0001
                }

                foreach (double length in more)
                {
                    s = length; // TU0001
                }
            }
        }
        """);

    [Fact]
    public Task Arrays() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] double[] lengths, [Metre] double m, [Second] double s, double p)
            {
                lengths[0] = m;
                lengths[1] = lengths[^1] + 1;
                lengths[0] = s; // TU0001
                lengths[0] = p; // TU0002
                var made = new[] { m, 0, m };
                s = made[0]; // TU0001
                _ = new[] { m, s }; // TU0001
                double[] listed = [m, p]; // TU0002
                var spread = new double[] { 0 };
                spread = [.. lengths, m];
                s = spread[0]; // TU0001
                var empty = new double[3];
                empty[0] = m;
                s = empty[0]; // TU0001
            }
        }
        """);

    [Fact]
    public Task ListAddAndOtherMembersOfGenericTypes() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] List<double> lengths, [Metre] double m, [Second] double s, double p, [Metre] double? maybe)
            {
                lengths.Add(m);
                lengths.Add(0);
                lengths.Add(s); // TU0001
                lengths.Add(p); // TU0002
                m = lengths[0];
                s = lengths[0]; // TU0001
                s = maybe.Value; // TU0001
                s = maybe.GetValueOrDefault(); // TU0001
                var made = new List<double> { m };
                made.Add(s); // TU0001
                _ = new List<double> { m, s }; // TU0001
                _ = lengths?.Count > 0;
            }
        }
        """);

    [Fact]
    public Task DeconstructionAndPatterns() => Analysis.CheckAsync("""
        record Trip([Metre] double Length);

        class C
        {
            void M(Trip trip, [Metre] double m, [Second] double s, object other)
            {
                var (a, b) = (m, s);
                (a, b) = (m, s);
                (a, b) = (s, m); // TU0001
                if (m is var same && trip is { Length: var length })
                {
                    s = same; // TU0001
                    s = length; // TU0001
                }

                s = m switch { var v => v }; // TU0001
            }
        }
        """);

    [Fact]
    public Task RunningTotalsAndMaximaTakeTheUnitOfTheirParts() => Analysis.CheckAsync("""
        class C
        {
            static void Take([Metre] double metres) { }

            void M([Metre] double m, [Metre] double[] all, [Second] double s)
            {
                var total = 0.0;
                total = total + m;
                Take(total);

                var max = 0.0;
                foreach (var x in all)
                {
                    max = Math.Max(max, x);
                }

                Take(max);
                s = max; // TU0001
            }
        }
        """);

    [Fact]
    public async Task ARunningTotalPassedOnWronglyIsOneError()
    {
        var diagnostics = await Analysis.DiagnoseAsync("""
            class C
            {
                static void Take([Second] double seconds) { }

                void M([Metre] double m)
                {
                    var total = 0.0;
                    total = total + m;
                    Take(total);
                }
            }
            """);

        Assert.Equal("TU0001", Assert.Single(diagnostics).Id);
    }

    [Fact]
    public Task ALocalThatOnlyWritesItselfIsPlain() => Analysis.CheckAsync("""
        class C
        {
            static void Take([Metre] double metres) { }

            void M()
            {
                var raw = 0;
                raw = raw + 1;
                Take(raw); // TU0002
            }
        }
        """);

    [Fact]
    public async Task APlainLocalAddedToAUnitIsOneError()
    {
        var diagnostics = await Analysis.DiagnoseAsync("""
            class C
            {
                void M([Metre] double m, double raw)
                {
                    var x = raw;
                    var t = x + m;
                    var u = t * 2;
                }
            }
            """);

        Assert.Equal("TU0002", Assert.Single(diagnostics).Id);
    }

    [Fact]
    public async Task OneMistakeGivesOneError()
    {
        var diagnostics = await Analysis.DiagnoseAsync("""
            class C
            {
                static void Take([Metre] double metres) { }

                [return: Metre]
                double M([Metre] double m, [Second] double s)
                {
                    var bad = m + s;
                    var next = bad * 2;
                    var total = 0.0;
                    total += next + m;
                    Take(bad);
                    Take(total);
                    return next - s;
                }
            }
            """);

        Assert.Equal("TU0001", Assert.Single(diagnostics).Id);
    }
}
