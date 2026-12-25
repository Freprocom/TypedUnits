using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>Writes into containers, atomic operations and types with several numeric type arguments.</summary>
public sealed class ContainerTests
{
    [Fact]
    public Task WritesGiveALocalContainerItsUnit() => Analysis.CheckAsync("""
        class C
        {
            static void Take([Metre] double[] array) { }
            static void TakeList([Metre] List<double> list) { }

            void M([Metre] double m, [Second] double s, double p)
            {
                var array = new double[2];
                array[0] = m;
                Take(array);

                var sums = new double[2];
                sums[0] += s;
                Take(sums); // TU0001

                var list = new List<double>();
                list.Add(m);
                TakeList(list);
                list.Add(s); // TU0001
                list[0] = p; // TU0002

                var stack = new Stack<double>();
                stack.Push(s);
                m = stack.Pop(); // TU0001

                var byName = new Dictionary<string, double>();
                byName["a"] = s;
                m = byName["a"]; // TU0001

                var plain = new double[2];
                plain[0] = p;
                Take(plain); // TU0002
            }
        }
        """);

    [Fact]
    public Task AtomicOperations() => Analysis.CheckAsync("""
        using System.Threading;

        class C
        {
            [Metre] long hits;
            [Metre] double total;

            void M([Metre] double m, [Second] double s, [Metre] long steps)
            {
                Interlocked.Increment(ref hits);
                Interlocked.Decrement(ref hits);
                Interlocked.Add(ref hits, steps);
                Interlocked.Add(ref hits, 1);
                Interlocked.Exchange(ref total, m);
                Interlocked.CompareExchange(ref total, m, 0);
                Volatile.Write(ref total, m);
                m = Volatile.Read(ref total) + Interlocked.Read(ref hits);
                Interlocked.Exchange(ref total, s); // TU0001
                Interlocked.CompareExchange(ref total, m, s); // TU0001
                Volatile.Write(ref total, s); // TU0001
                s = Interlocked.Increment(ref hits); // TU0001
                var sum = 0.0;
                Interlocked.Exchange(ref sum, m);
                s = sum; // TU0001
                int done = 0;
                Interlocked.Increment(ref done);
            }
        }
        """);

    [Fact]
    public Task TheLastNumericTypeArgumentIsDescribed() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] Dictionary<int, double> byId, [Metre] double m, [Second] double s, int key)
            {
                m = byId[key] + byId[0];
                byId[key] = m;
                byId.Add(key, m);
                _ = byId.ContainsKey(key);
                m = byId.GetValueOrDefault(key);
                s = byId[key]; // TU0001
                byId[key] = s; // TU0001
                byId.Add(key, s); // TU0001
                if (byId.TryGetValue(key, out var found))
                {
                    s = found; // TU0001
                }

                foreach (var pair in byId)
                {
                    m = pair.Value;
                    s = pair.Value; // TU0001
                    m = pair.Key; // TU0002
                }

                s = byId.Select(pair => pair.Value).First(); // TU0001
                _ = new Dictionary<int, double>(byId)[0] + s; // TU0001
                var made = new Dictionary<int, double> { { key, m } };
                s = made[0]; // TU0001
                var indexed = new Dictionary<int, double> { [key] = m };
                s = indexed[0]; // TU0001
            }
        }
        """);
}
