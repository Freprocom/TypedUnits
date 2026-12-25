using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>Locals that take their unit from a call or from a write to one of their elements.</summary>
public sealed class FalseErrorTests
{
    [Fact]
    public Task FillGivesALocalContainerTheUnitOfTheValue() => Analysis.CheckAsync("""
        class C
        {
            static void Take([Metre] double[] array) { }
            static void Put<T>(List<T> list, T value) => list.Add(value);

            void M([Metre] double m, [Second] double s, [Metre] double[] metres, double p, int n)
            {
                var filled = new double[n];
                Array.Fill(filled, m);
                Take(filled);
                Array.Fill(filled, s); // TU0001

                var list = new List<double>();
                Put(list, s);
                m = list[0]; // TU0001

                var plain = new double[n];
                Array.Fill(plain, p);
                Take(plain); // TU0002

                var searched = new double[n];
                _ = Array.IndexOf(searched, m);
                Take(searched);

                var zeros = new double[n];
                Array.Fill(zeros, 0);
                Take(zeros); // TU0002
                Array.Fill(metres, s); // TU0001

                var read = new double[n];
                var first = read[0];
                Array.Fill(read, m);
                _ = first + s; // TU0001
            }
        }
        """);

    [Fact]
    public Task CopiesGiveALocalDestinationTheSourceUnit() => Analysis.CheckAsync("""
        class C
        {
            static void Take([Metre] double[] array) { }
            static void TakeSeconds([Second] double[] array) { }

            void M([Metre] double[] flows, [Metre] List<double> list, [Second] double[] times, double[] plain, int n)
            {
                var copy = new double[n];
                Array.Copy(flows, copy, n);
                Take(copy);
                TakeSeconds(copy); // TU0001

                var ranged = new double[n];
                Array.Copy(flows, 0, ranged, 0, n);
                Take(ranged);

                var constrained = new double[n];
                Array.ConstrainedCopy(flows, 0, constrained, 0, n);
                Take(constrained);

                var fromArray = new double[n];
                flows.CopyTo(fromArray, 0);
                Take(fromArray);

                var fromList = new double[n];
                list.CopyTo(fromList);
                Take(fromList);

                var listPart = new double[n];
                list.CopyTo(0, listPart, 0, n);
                Take(listPart);

                var fromSpan = new double[n];
                flows.AsSpan().CopyTo(fromSpan);
                Take(fromSpan);

                var fromReadOnly = new double[n];
                ((ReadOnlySpan<double>)flows).CopyTo(fromReadOnly);
                Take(fromReadOnly);

                ICollection<double> collection = list;
                var fromCollection = new double[n];
                collection.CopyTo(fromCollection, 0);
                Take(fromCollection);

                Array.Copy(flows, times, n); // TU0001
                flows.CopyTo(times, 0); // TU0001
                list.CopyTo(times); // TU0001
                flows.AsSpan().CopyTo(times); // TU0001
                Array.Copy(plain, times, n); // TU0002
                Array.Copy(flows, plain, n); // TU0002

                var mine = new double[n];
                var other = new double[n];
                Array.Copy(mine, other, n);
                Array.Copy(other, mine, n);
            }
        }
        """);

    [Fact]
    public Task AWriteToATupleElementGivesItAUnit() => Analysis.CheckAsync("""
        class C
        {
            static void Take([Metre] double x) { }
            static void Time([Second] double x) { }
            static void Get([Second] out double x) => x = 1;

            void M([Metre] double[] flows, [Metre] double m, [Second] double s, double p)
            {
                var totals = (In: 0.0, Out: 0.0);
                foreach (var f in flows)
                {
                    totals.In += f;
                    totals.Out += s;
                }

                Take(totals.In);
                Time(totals.Out);
                Take(totals.Out); // TU0001
                Take(totals.Item1);
                var (first, second) = totals;
                Take(first);
                Take(second); // TU0001

                var (a, b) = (0.0, 0.0);
                var assigned = (A: a, B: b);
                assigned.A = m;
                Take(assigned.A);
                Time(assigned.A); // TU0001
                assigned.A += s; // TU0001
                assigned.A = p; // TU0002

                (double Left, double Right) sides = default;
                (sides.Left, sides.Right) = (m, s);
                Take(sides.Left);
                Take(sides.Right); // TU0001

                var written = (Value: 0.0, Count: 0);
                Get(out written.Value);
                Take(written.Value); // TU0001

                var nested = (Inner: (A: 0.0, B: 0.0), C: 0.0);
                nested.Inner.A += m;
                Take(nested.Inner.A);
                Time(nested.Inner.A); // TU0001

                var held = (Samples: new double[2], Count: 0);
                held.Samples[0] = s;
                Take(held.Samples[0]); // TU0001

                var replaced = (A: 0.0, B: 0.0);
                replaced.A = m;
                replaced = (p, 0);
                Take(replaced.A);

                var early = (A: 0.0, B: 0.0);
                for (var i = 0; i < 3; i++)
                {
                    early.A += m;
                    var seen = early.B;
                    Time(seen);
                    var later = s + 0.0;
                    early.B += later;
                }
            }
        }
        """);

    [Fact]
    public Task ATupleOfTypeParametersIsAGroup() => Analysis.CheckAsync("""
        class C
        {
            static void Take([Metre] double x) { }
            static void Time([Second] double x) { }
            static (T First, TOther Other) Pair<T, TOther>(T first, TOther other) => (first, other);
            static (T Min, T Max) Range<T>(List<T> values) => (values[0], values[0]);
            static Task<(T, TOther)> Later<T, TOther>(T first, TOther other) => Task.FromResult((first, other));

            async Task M([Metre] List<double> lots, [Second] List<double> flows, [Metre] double m, [Second] double s)
            {
                foreach (var pair in lots.Zip(flows))
                {
                    Take(pair.First);
                    Time(pair.Second);
                    Take(pair.Item2); // TU0001
                }

                foreach (var (lot, flow) in lots.Zip(flows))
                {
                    Take(lot);
                    Take(flow); // TU0001
                }

                var zipped = lots.Zip(flows).Select(pair => pair.First / pair.Second).ToList();
                m = zipped[0]; // TU0001

                var three = lots.Zip(flows, lots).First();
                Take(three.Third);
                Take(three.Second); // TU0001

                var two = Pair(m, s);
                Take(two.First);
                Take(two.Other); // TU0001

                var range = Range(flows);
                Take(range.Min); // TU0001

                var (a, b) = await Later(m, s);
                Take(a);
                Take(b); // TU0001

                foreach (var (index, value) in lots.Index())
                {
                    Take(value);
                    Take(index); // TU0002
                }
            }
        }
        """);
}
