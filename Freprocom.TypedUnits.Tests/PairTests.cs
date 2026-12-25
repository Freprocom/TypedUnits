using System.Globalization;
using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>A type with two type arguments of numbers keeps a unit for each of them.</summary>
public sealed class PairTests
{
    private const string Tank = """
        [Exact] sealed class Gram : Unit;
        [Exact] sealed class Litre : Unit;

        static class Tank
        {
            static void Heavy([Gram] decimal grams) { }
            static void Full([Litre] decimal litres) { }

        """;

    [Fact]
    public Task WritesGiveKeysAndValuesTheirUnits() => Analysis.CheckAsync(Tank + """
            static void Indexer(decimal mass, decimal volume)
            {
                Dictionary<decimal, decimal> bins = [];
                bins[mass.As<Gram>()] = volume.As<Litre>();
                foreach (var bin in bins)
                {
                    Heavy(bin.Key);
                    Full(bin.Value);
                    Full(bin.Key); // TU0001
                    Heavy(bin.Value); // TU0001
                }
            }

            static void Added(decimal mass, decimal volume)
            {
                var added = new Dictionary<decimal, decimal>();
                added.Add(mass.As<Gram>(), volume.As<Litre>());
                foreach (var bin in added)
                {
                    Heavy(bin.Key);
                    Full(bin.Value);
                }
            }

            static void KeysOnly(decimal mass)
            {
                var added = new Dictionary<decimal, decimal>();
                added.Add(mass.As<Gram>(), 1);
                foreach (var bin in added)
                {
                    Heavy(bin.Key);
                    Full(bin.Value); // TU0002
                }
            }
        }
        """);

    [Fact]
    public Task AKeyWithAnotherUnitIsReported() => Analysis.CheckAsync(Tank + """
            static void M([Gram] decimal grams, [Litre] decimal litres, decimal plain)
            {
                var bins = new Dictionary<decimal, decimal>();
                bins[grams] = litres;
                _ = bins[grams];
                _ = bins[litres]; // TU0001
                _ = bins.ContainsKey(litres); // TU0001
                _ = bins.TryGetValue(litres, out _); // TU0001
                _ = bins.GetValueOrDefault(litres); // TU0001
                bins[plain] = litres; // TU0002
                bins.Add(grams, grams); // TU0001
                _ = bins[1];
            }
        }
        """);

    [Fact]
    public Task AMixBesideAKeyWithAUnitIsReportedOnce() => Analysis.CheckAsync(Tank + """
            static void M([Gram] decimal grams, [Litre] decimal litres, decimal plain)
            {
                var looked = new Dictionary<decimal, decimal>();
                looked[grams] = looked.GetValueOrDefault(plain) + litres; // TU0002
                foreach (var bin in looked)
                {
                    Full(bin.Value);
                }

                var summed = new Dictionary<decimal, decimal>();
                summed.Add(grams, grams + litres); // TU0001
                Full(summed.Values.First());
            }
        }
        """);

    [Theory]
    [InlineData("Dictionary<decimal, decimal>")]
    [InlineData("SortedDictionary<decimal, decimal>")]
    [InlineData("SortedList<decimal, decimal>")]
    [InlineData("System.Collections.Concurrent.ConcurrentDictionary<decimal, decimal>")]
    public Task EveryDictionary(string type) => Analysis.CheckAsync(Tank + $$"""
            static void M([Gram] decimal grams, [Litre] decimal litres)
            {
                var bins = new {{type}}();
                bins[grams] = litres;
                foreach (var key in bins.Keys)
                {
                    Heavy(key);
                    Full(key); // TU0001
                }

                foreach (var value in bins.Values)
                {
                    Full(value);
                    Heavy(value); // TU0001
                }

                if (bins.TryGetValue(grams, out var found))
                {
                    Full(found);
                    Heavy(found); // TU0001
                }

                IReadOnlyDictionary<decimal, decimal> view = bins;
                Heavy(view.Keys.First());
                Full(view.Values.First());
                Full(view[grams]);
                _ = view[litres]; // TU0001
                Full(view.GetValueOrDefault(grams));
            }
        }
        """);

    [Fact]
    public Task CreationsAndInitializers() => Analysis.CheckAsync(Tank + """
            static void M([Gram] decimal grams, [Litre] decimal litres)
            {
                var listed = new Dictionary<decimal, decimal> { { grams, litres } };
                Heavy(listed.Keys.First());
                Full(listed.Values.First());
                var indexed = new Dictionary<decimal, decimal> { [grams] = litres };
                Heavy(indexed.Keys.First());
                Full(indexed.Values.First());
                var copy = new Dictionary<decimal, decimal>(indexed);
                Heavy(copy.Keys.First());
                Full(copy.Keys.First()); // TU0001
                var ordered = new SortedDictionary<decimal, decimal>(Comparer<decimal>.Default);
                ordered[grams] = litres;
                Heavy(ordered.Keys.First());
                var pair = new KeyValuePair<decimal, decimal>(grams, litres);
                Heavy(pair.Key);
                Full(pair.Value);
                Heavy(pair.Value); // TU0001
                var made = KeyValuePair.Create(grams, litres);
                Heavy(made.Key);
                Full(made.Value);
                List<KeyValuePair<decimal, decimal>> pairs = [pair, made];
                Heavy(pairs[0].Key);
                Full(pairs[0].Value);
                var wrong = new Dictionary<decimal, decimal> { { grams, litres }, { litres, litres } }; // TU0001
            }
        }
        """);

    [Fact]
    public Task QueriesOverThePairs() => Analysis.CheckAsync(Tank + """
            static void M([Gram] decimal grams, [Litre] decimal litres)
            {
                var bins = new Dictionary<decimal, decimal>();
                bins[grams] = litres;
                foreach (var bin in bins.OrderBy(static b => b.Key).Where(b => b.Value > litres))
                {
                    Heavy(bin.Key);
                    Full(bin.Value);
                }

                Heavy(bins.Select(p => p.Key).First());
                Full(bins.Select(p => p.Key).First()); // TU0001
                Full(bins.Sum(p => p.Value));
                Heavy(bins.ToList()[0].Key);
                Full(bins.ToArray()[0].Value);
                _ = bins.Where(p => p.Key > litres); // TU0001

                var turned = bins.ToDictionary(p => p.Value, p => p.Key);
                Full(turned.Keys.First());
                Heavy(turned.Values.First());

                var made = new[] { 1, 2 }.ToDictionary(i => i * grams, i => i * litres);
                Heavy(made.Keys.First());
                Full(made.Values.First());

                var same = bins.ToDictionary();
                Heavy(same.Keys.First());
                Full(same.Values.First());

                var grouped = bins.GroupBy(p => p.Key, p => p.Value).First();
                Heavy(grouped.Key);
                Full(grouped.Sum());
                Heavy(grouped.First()); // TU0001
                foreach (var one in grouped)
                {
                    Full(one);
                }
            }
        }
        """);

    [Fact]
    public Task Deconstructed() => Analysis.CheckAsync(Tank + """
            static void M([Gram] decimal grams, [Litre] decimal litres)
            {
                var bins = new Dictionary<decimal, decimal>();
                bins[grams] = litres;
                foreach (var (k, v) in bins)
                {
                    Heavy(k);
                    Full(v);
                    Full(k); // TU0001
                }

                var (first, second) = bins.First();
                Heavy(first);
                Full(second);
                Heavy(second); // TU0001

                var packed = new Dictionary<decimal, (decimal Net, int Count)>();
                packed[grams] = (litres, 1);
                foreach (var (mass, row) in packed)
                {
                    Heavy(mass);
                    Full(row.Net);
                }
            }
        }
        """);

    [Fact]
    public Task AUsersOwnPairAndNesting() => Analysis.CheckAsync("""
        record Pair<TFirst, TSecond>(TFirst First, TSecond Second);

        sealed class Held<A, B>
        {
            public A Left = default!;
            public B Right { get; set; } = default!;
            public void Deconstruct(out A left, out B right, out int count) => (left, right, count) = (Left, Right, 2);
            public void Deconstruct(out A left, out B right) => (left, right) = (Left, Right);
        }

        """ + Tank + """
            static Pair<T, U> Make<T, U>(T first, U second) => new(first, second);

            static void M([Gram] decimal grams, [Litre] decimal litres)
            {
                var pair = new Pair<decimal, decimal>(grams, litres);
                Heavy(pair.First);
                Full(pair.Second);
                Full(pair.First); // TU0001
                var (mass, volume) = pair;
                Heavy(mass);
                Full(volume);
                Heavy(volume); // TU0001
                var made = Make(grams, litres);
                Heavy(made.First);
                Full(made.Second);
                Heavy(made.Second); // TU0001

                var nested = new Dictionary<int, Dictionary<decimal, decimal>>();
                nested.Add(1, new Dictionary<decimal, decimal> { [grams] = litres });
                Heavy(nested[1].Keys.First());
                Full(nested[1].Values.First());
                Heavy(nested.Keys.First()); // TU0002

                var named = new Dictionary<string, Pair<decimal, decimal>>();
                named["a"] = pair;
                Heavy(named["a"].First);
                Full(named["a"].Second);
                Full(named["a"].First); // TU0001

                var tuple = Tuple.Create(grams, litres);
                Heavy(tuple.Item1);
                Full(tuple.Item2);
                Heavy(tuple.Item2); // TU0001

                var held = new Held<decimal, decimal>();
                Held<decimal, decimal> other = held;
                Heavy(other.Left); // TU0002
                Heavy(Make(grams, litres).First);
                other.Left = grams;
                var (left, right) = other;
                Heavy(left); // TU0002

                var inner = new Dictionary<decimal, decimal> { [grams] = litres };
                var outer = new Dictionary<decimal, Dictionary<decimal, decimal>>();
                outer[litres] = inner;
                Full(outer.Keys.First());
                Heavy(outer[litres].Keys.First());
                Full(outer[litres].Values.First());
            }

            static void Chosen([Gram] decimal grams, [Litre] decimal litres, bool first)
            {
                var some = new Dictionary<decimal, decimal> { [grams] = litres };
                var more = new Dictionary<decimal, decimal> { [grams] = litres };
                var turned = new Dictionary<decimal, decimal> { [litres] = grams };
                var chosen = first ? some : more;
                Heavy(chosen.Keys.First());
                _ = first ? some : turned; // TU0001
                Heavy(some.Concat(more).ToDictionary().Keys.First());
                Heavy([.. some.Keys, .. more.Keys]);
                some = turned; // TU0001
            }

            static void Heavy([Gram] decimal[] grams) { }

            static void Grouped([Gram] decimal grams, [Litre] decimal litres)
            {
                var bins = new Dictionary<decimal, decimal> { [grams] = litres };
                var group = bins.GroupBy(pair => litres).First();
                Full(group.Key);
                Heavy(group.First().Key);
                Heavy(group.Select(pair => pair.Key).First());
                foreach (var pair in group)
                {
                    Heavy(pair.Key);
                    Full(pair.Value);
                }
            }
        }
        """);

    [Fact]
    public Task WhatIsNeverWrittenBesideAKeyHasNoUnit() => Analysis.CheckAsync(Tank + """
            static void M([Gram] decimal grams)
            {
                var seen = new Dictionary<decimal, decimal>();
                _ = seen.ContainsKey(grams);
                Heavy(seen.Keys.First());
                Full(seen.Values.First()); // TU0002

                // A lambda's parameter over constants is one.
                _ = new[] { KeyValuePair.Create(grams, 1m) }.Select(pair => pair.Value + grams);
            }
        }
        """);

    [Fact]
    public Task APairWaitsForItsKey() => Analysis.CheckAsync(Tank + """
            static void M(decimal plain, [Litre] decimal litres)
            {
                var key = plain;
                var pair = KeyValuePair.Create(key, litres);
                Full(pair.Value);
                Heavy(pair.Key); // TU0002
            }
        }
        """);

    [Fact]
    public Task WhatIsBesideAConstantOrAMix() => Analysis.CheckAsync(Tank + """
            [Gram] static Dictionary<decimal, decimal> grams = [];
            [Litre] static Dictionary<decimal, decimal> litres = [];

            static void M(bool first)
            {
                Heavy(default(KeyValuePair<decimal, decimal>).Key);
                Heavy((first ? grams : litres).Keys.First()); // TU0001
            }
        }
        """);

    [Fact]
    public async Task AKeyIsNamedAsTheKey()
    {
        var diagnostics = await Analysis.DiagnoseAsync("""
            class C
            {
                void M([Metre] double metres, [Second] double seconds)
                {
                    var bins = new Dictionary<double, double> { [metres] = seconds };
                    _ = bins.ContainsKey(seconds);
                }
            }
            """);

        Assert.Equal(
            "'seconds' is Second (parameter 'seconds', Test.cs:3), but the TKey of 'bins' is Metre (parameter 'metres', Test.cs:3)",
            Assert.Single(diagnostics).GetMessage(CultureInfo.InvariantCulture));
    }

    [Fact]
    public Task ADeclaredUnitIsThatOfTheValues() => Analysis.CheckAsync(Tank + """
            [Litre] static Dictionary<decimal, decimal> stock = [];

            static void Take([Litre] Dictionary<decimal, decimal> litres) { }

            static void M([Gram] decimal grams, [Litre] decimal litres)
            {
                stock[grams] = litres;
                stock[litres] = litres;
                stock[1] = grams; // TU0001
                _ = stock.GetValueOrDefault(grams);
                foreach (var bin in stock)
                {
                    Full(bin.Value);
                    Heavy(bin.Key); // TU0002
                }

                var view = stock;
                view[grams] = litres;
                Full(view[grams]);

                var mine = new Dictionary<decimal, decimal>();
                mine[grams] = litres;
                Take(mine);
                mine = stock;
            }
        }
        """);
}
