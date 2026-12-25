using System.Globalization;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>A local that holds a number that was read takes the unit of the first declared place it goes to.</summary>
public sealed class LocalReadTests
{
    [Fact]
    public Task TheFirstPlaceInTheSourceCounts() => Analysis.CheckAsync("""
        sealed class Usd : Unit;
        sealed class Eur : Unit;

        class C
        {
            [Usd] decimal fee;
            [Eur] decimal tax;

            void M(string s)
            {
                var price = decimal.Parse(s);
                fee = price;
                tax = price; // TU0001

                var other = decimal.Parse(s);
                tax = other;
                fee = other; // TU0001
            }
        }
        """);

    [Fact]
    public async Task TheMessageNamesWhereTheFirstUnitCameFrom()
    {
        var all = await Analysis.DiagnoseAsync("""
            sealed class Usd : Unit;
            sealed class Eur : Unit;

            class C
            {
                [Usd] decimal fee;
                [Eur] decimal tax;

                void M(string s)
                {
                    var price = decimal.Parse(s);
                    fee = price;
                    tax = price;
                }
            }
            """);

        var mix = Assert.Single(all);
        Assert.Equal(
            "'price' is Usd (field 'C.fee', Test.cs:6), but 'tax' is Eur (field 'C.tax', Test.cs:7)",
            mix.GetMessage(CultureInfo.InvariantCulture));
    }

    [Fact]
    public Task EveryKindOfLocal() => Analysis.CheckAsync("""
        sealed class Usd : Unit;
        sealed class Eur : Unit;

        record Level([Usd] decimal Price, [Eur] decimal Size);

        class C
        {
            [Usd] decimal fee;
            [Eur] decimal tax;

            void Out(string s)
            {
                if (!decimal.TryParse(s, out var price))
                {
                    price = 0;
                }

                fee = price;
                tax = price; // TU0001
            }

            void Deconstructed(string s)
            {
                var (price, size) = (decimal.Parse(s), decimal.Parse(s));
                var level = new Level(price, size); // TU0001
                tax = price;
                fee = size;
            }

            void Tuple(string s)
            {
                var pair = (decimal.Parse(s), decimal.Parse(s));
                fee = pair.Item1;
                tax = pair.Item2;
                tax = pair.Item1; // TU0001
            }

            void Lambda(string[] texts)
            {
                var all = texts.Select(decimal.Parse).Select(price => new Level(price, 0));
                var more = texts.Select(text => decimal.Parse(text)).Select(price =>
                {
                    fee = price;
                    tax = price; // TU0001
                    return price;
                });
            }

            void Several(string s, bool flag)
            {
                decimal price = 0;
                if (flag)
                {
                    price = decimal.Parse(s);
                }
                else
                {
                    price = int.Parse(s);
                }

                fee = price;
                tax = price; // TU0001
            }

            void Matched(string s)
            {
                if ((decimal?)decimal.Parse(s) is { } price)
                {
                    fee = price;
                    tax = price; // TU0001
                }
            }

            void Copied(string s)
            {
                var first = decimal.Parse(s);
                var second = -first * 100;
                fee = second;
                tax = first; // TU0001
            }
        }
        """);

    [Fact]
    public Task WhatIsReadFromALocalTakesItsUnitFirst() => Analysis.CheckAsync("""
        sealed class Usd : Unit;
        sealed class Eur : Unit;

        class C
        {
            [Usd] decimal fee;
            [Eur] decimal tax;

            void Listed(string s)
            {
                var list = new List<decimal> { decimal.Parse(s) };
                var first = list[0];
                tax = first;
                fee = list[0]; // TU0001
            }

            void Looped(string s)
            {
                var list = new[] { decimal.Parse(s) };
                foreach (var one in list)
                {
                    fee = one;
                    tax = one; // TU0001
                }

                tax = list[0]; // TU0001
            }
        }
        """);

    [Fact]
    public Task Containers() => Analysis.CheckAsync("""
        sealed class Usd : Unit;
        sealed class Eur : Unit;

        class C
        {
            [Usd] decimal fee;
            [Usd] List<decimal> fees = [];
            [Eur] decimal tax;

            void M(string[] texts)
            {
                var list = new List<decimal>(texts.Length);
                foreach (var text in texts)
                {
                    list.Add(decimal.Parse(text));
                }

                fees = list;
                foreach (var one in list)
                {
                    tax = one; // TU0001
                }

                var parsed = texts.Select(decimal.Parse).ToArray();
                fee = parsed[0];
                tax = parsed[1]; // TU0001

                var copied = new decimal[2];
                copied[0] = decimal.Parse(texts[0]);
                Array.Copy(new[] { fee }, copied, 1);
                tax = copied[0]; // TU0001
            }
        }
        """);

    [Fact]
    public Task AUnitFromAValueBesideIt() => Analysis.CheckAsync("""
        sealed class Usd : Unit;
        sealed class Eur : Unit;

        class C
        {
            [Usd] decimal fee;
            [Eur] decimal tax;

            void Written(string s)
            {
                var price = decimal.Parse(s);
                price = fee;
                tax = price; // TU0001
            }

            void Added(string s)
            {
                var price = decimal.Parse(s);
                var total = price + fee;
                tax = price; // TU0001
            }

            void Compared(string s)
            {
                var price = decimal.Parse(s);
                if (price > fee)
                {
                    tax = price; // TU0001
                }
            }

            void Given(string s)
            {
                var price = decimal.Parse(s);
                fee = price.As<Usd>();
                tax = price; // TU0001
            }

            void Added2(string s)
            {
                var price = decimal.Parse(s);
                price += fee;
                tax = price; // TU0001
            }
        }
        """);

    [Fact]
    public Task AConstantInALocalIsHeldAgainstTheRangeItTakes() => Analysis.CheckAsync("""
        [InRange(0, 100)] sealed class Percent : Unit;

        class C
        {
            [Percent] decimal share;

            void Written(string s)
            {
                var read = decimal.Parse(s);
                read = 200; // TU0006
                share = read;
            }

            void Compared(string s)
            {
                var read = decimal.Parse(s);
                if (read > 200) // TU0006
                {
                    read = 100;
                }

                share = read;
            }

            void Matched(string s)
            {
                var read = decimal.Parse(s);
                share = read;
                if (read is > 200) // TU0006
                {
                }
            }

            void Summed(string s)
            {
                var total = decimal.Parse(s);
                total += 200;
                total = 200;
                share = total;
            }
        }
        """);

    [Fact]
    public Task ArithmeticWrittenBackAfterTheUnitKeepsIt() => Analysis.CheckAsync("""
        sealed class Usd : Unit;

        class C
        {
            [Usd] decimal fee;

            void M(string s, decimal own, bool flag)
            {
                var summed = decimal.Parse(s);
                fee = summed;
                summed = summed + 1;

                var chosen = decimal.Parse(s);
                fee = chosen;
                chosen = flag ? chosen + 1 : chosen;

                var scaled = decimal.Parse(s);
                fee = scaled;
                scaled = scaled * scaled * own; // TU0001

                var offset = decimal.Parse(s);
                fee = offset;
                offset = offset * offset + 1; // TU0001

                var early = decimal.Parse(s);
                early = early * early;
                fee = early; // TU0002
            }
        }
        """);

    [Fact]
    public Task WithANumberOfTheUsersOwnItIsNotOpen() => Analysis.CheckAsync("""
        using System.Threading;

        sealed class Usd : Unit;

        class C
        {
            [Usd] decimal fee;
            [Usd] int cents;
            [Usd] decimal[] fees = [];

            void Written(string s, decimal own)
            {
                var price = decimal.Parse(s);
                fee = price; // TU0002
                price = own;
            }

            void Chosen(string s, decimal own, bool flag)
            {
                var price = flag ? decimal.Parse(s) : own;
                fee = price; // TU0002
            }

            void Copied(string s, decimal[] own)
            {
                var all = new[] { decimal.Parse(s) };
                Array.Copy(own, all, 1);
                fees = all; // TU0002
            }

            void Computed(string s, decimal factor)
            {
                var added = decimal.Parse(s);
                added += factor;
                fee = added; // TU0002

                var counted = int.Parse(s);
                counted *= counted;
                cents = counted; // TU0002

                var scaled = decimal.Parse(s);
                fee = scaled *= factor; // TU0002
                fee = scaled; // TU0002

                var scaledByALiteral = decimal.Parse(s);
                scaledByALiteral *= 100;
                scaledByALiteral /= 2;
                fee = scaledByALiteral;

                var shifted = int.Parse(s);
                shifted <<= 1;
                cents = shifted; // TU0002

                var atomic = int.Parse(s);
                Interlocked.Add(ref atomic, (int)factor);
                cents = atomic; // TU0002

                var list = new[] { int.Parse(s) };
                list[0] %= 10;
                cents = list[0]; // TU0002
            }

            void Keys(string s)
            {
                var levels = new Dictionary<decimal, decimal> { [decimal.Parse(s)] = fees[0] };
                foreach (var key in levels.Keys)
                {
                    fee = key; // TU0002
                }
            }

            void Grouped(string s)
            {
                var read = new { Price = decimal.Parse(s) };
                fee = read.Price; // TU0002
            }
        }
        """);

    [Fact]
    public Task LocalsWrittenFromEachOther() => Analysis.CheckAsync("""
        sealed class Usd : Unit;
        sealed class Eur : Unit;

        class C
        {
            [Usd] decimal fee;
            [Eur] decimal tax;

            void M(string s)
            {
                var first = decimal.Parse(s);
                var second = decimal.Parse(s);
                for (var i = 0; i < 3; i++)
                {
                    var held = first;
                    first = second;
                    second = held;
                }

                fee = first;
                tax = second; // TU0001
            }
        }
        """);

    [Fact]
    public Task APlainNumberThatArrivesLateStillCounts() => Analysis.CheckAsync("""
        sealed class Usd : Unit;

        class C
        {
            [Usd] decimal fee;

            void M(string s, decimal own)
            {
                var first = decimal.Parse(s);
                var second = first;
                var third = second;
                var fourth = third;
                for (var i = 0; i < 3; i++)
                {
                    fee = fourth; // TU0002
                    fourth = third;
                    third = second;
                    second = own;
                }
            }
        }
        """);

    /// <summary>
    /// The declarations say the units, so nothing else says which of two numbers is which: one list can't take both
    /// without it. Where <c>As</c> says it at the read, numbers passed in the wrong order are reported.
    /// </summary>
    [Fact]
    public Task SwappedNumbersAreSeen() => Analysis.CheckAsync("""
        sealed class Usd : Unit;
        sealed class Share : Unit;

        record Level([Usd] decimal Price, [Share] decimal Size);

        class C
        {
            Level Open(string first, string second)
            {
                var price = decimal.Parse(first);
                var size = decimal.Parse(second);
                return new Level(size, price); // TU0011
            }

            Level Said(string first, string second)
            {
                var price = decimal.Parse(first).As<Usd>();
                var size = decimal.Parse(second).As<Share>();
                return new Level(
                    size, // TU0001
                    price); // TU0001
            }
        }
        """);

    [Fact]
    public Task WhatIsComputedFromALocalSeesTheUnitItTakes() => Analysis.CheckAsync("""
        sealed class Usd : Unit;
        sealed class Share : Unit;

        record Level([Per<Usd, Share>] decimal Price, [Share] decimal Size);

        class C
        {
            [Usd] decimal fee;

            void Right([Per<Usd, Share>] decimal price, string s)
            {
                var size = decimal.Parse(s);
                var cost = price * size;
                var level = new Level(price, size);
                fee = cost;
            }

            void Wrong([Per<Usd, Share>] decimal price, string s)
            {
                var size = decimal.Parse(s);
                var cost = price * size;
                var level = new Level(price, size);
                level = new Level(cost, 0); // TU0001
            }

            void BothRead(string s)
            {
                var price = decimal.Parse(s).As<Per<Usd, Share>>();
                var size = decimal.Parse(s);
                var cost = price * size;
                var level = new Level(price, size);
                fee = cost;
            }

            void BothReadWrong(string s)
            {
                var price = decimal.Parse(s).As<Per<Usd, Share>>();
                var size = decimal.Parse(s);
                var cost = price * size;
                var level = new Level(price, size);
                level = new Level(cost, 0); // TU0001
            }
        }
        """);

    [Fact]
    public Task LoopsSettle() => Analysis.CheckAsync("""
        sealed class Usd : Unit;
        sealed class Eur : Unit;

        class C
        {
            [Usd] decimal fee;
            [Eur] decimal tax;

            static void Take([Count<Row>] decimal row) { }

            // A sum and what was added to it have one unit, the first one asked of either.
            void SumAndOne(string s)
            {
                var total = 0m;
                var one = decimal.Parse(s);
                total += one;
                fee = total;
                tax = one; // TU0001
            }

            void Sum(string[] texts)
            {
                var total = 0m;
                foreach (var text in texts)
                {
                    total += decimal.Parse(text);
                }

                fee = total;
                tax = total; // TU0001
            }

            void SumOntoAUnit(string[] texts)
            {
                var total = fee;
                foreach (var text in texts)
                {
                    var one = decimal.Parse(text);
                    total += one;
                    Take(one.As<Count<Row>>()); // TU0005
                }

                fee = total;
            }

            void UsedBeforeItIsRead(string s)
            {
                var last = 0m;
                var held = 0m;
                for (var i = 0; i < 3; i++)
                {
                    fee = held;
                    held = last;
                    last = decimal.Parse(s);
                }
            }

            void Counted(string s)
            {
                var count = int.Parse(s);
                for (var i = 0; i < count; i++)
                {
                    Take(i); // TU0002
                }
            }
        }
        """);
}
