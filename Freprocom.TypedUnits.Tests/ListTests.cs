using System.Globalization;
using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>In one argument list the numbers without a unit yet may only go to places of a single unit.</summary>
public sealed class ListTests
{
    private const string Units = """
        using System.Globalization;

        sealed class Price : Unit;
        sealed class Size : Unit;
        sealed class Fee : Unit;

        static class Read
        {
            [return: Same] public static decimal Value(string s) => decimal.Parse(s, CultureInfo.InvariantCulture);
        }

        """;

    /// <summary>The line numbers of expected diagnostics count the lines above the class too.</summary>
    private static Task CheckAsync(string source) => Analysis.CheckAsync(Units + source);

    [Theory]
    [InlineData("static void Take([Price] decimal price, [Size] decimal size) { }", "Take({0}, {1})")]
    [InlineData("sealed class Level { public Level([Price] decimal price, [Size] decimal size) { } }", "_ = new Level({0}, {1})")]
    [InlineData("sealed record Level([Price] decimal Price, [Size] decimal Size);", "_ = new Level({0}, {1})")]
    [InlineData("sealed record Level([Price] decimal Price, [Size] decimal Size); Level held = null!;", "held = new({0}, {1})")]
    [InlineData("int this[[Price] decimal price, [Size] decimal size] => 0;", "_ = this[{0}, {1}]")]
    [InlineData("delegate void Taker([Price] decimal price, [Size] decimal size); Taker taker = null!;", "taker({0}, {1})")]
    [InlineData("sealed class Book : List<int> { public void Add([Price] decimal price, [Size] decimal size) { } }", "_ = new Book {{ {{ {0}, {1} }} }}")]
    [InlineData("static void Take<T>([Price] decimal price, T other, [Size] decimal size) { }", "Take({0}, 1, {1})")]
    [InlineData("static void Take([Plain] decimal ratio, [Size] decimal size) { }", "Take({0}, {1})", "Plain", "TU0002")]
    [InlineData("static void Take([Price(Element = \"Item1\")] [Size(Element = \"Item2\")] (decimal, decimal) pair) { }", "Take(({0}, {1}))")]
    public Task EveryKindOfList(
        string declarations, string call, string first = "Price", string caught = "TU0001")
    {
        var line = string.Format(CultureInfo.InvariantCulture, call, "Read.Value(a)", "Read.Value(b)");
        var said = string.Format(CultureInfo.InvariantCulture, call, $"Read.Value(a).As<{first}>()", "Read.Value(b)");
        var exchanged = string.Format(CultureInfo.InvariantCulture, call, "Read.Value(b)", $"Read.Value(a).As<{first}>()");
        return CheckAsync($$"""
            class C
            {
                {{declarations}}

                void M(string a, string b)
                {
                    {{line}}; // TU0011
                    {{said}};
                    {{exchanged}}; // {{caught}}
                }
            }
            """);
    }

    [Fact]
    public Task LocalFunctions() => CheckAsync("""
        class C
        {
            void M(string a, string b)
            {
                static void Take([Price] decimal price, [Size] decimal size) { }

                Take(Read.Value(a), Read.Value(b)); // TU0011
                Take(Read.Value(a).As<Price>(), Read.Value(b));
                Take(Read.Value(b), Read.Value(a).As<Price>()); // TU0001
            }
        }
        """);

    [Fact]
    public Task ExtensionMethodsTakeTheReceiverAsTheFirstArgument() => CheckAsync("""
        static class Extensions
        {
            public static void Take([Price] this decimal price, [Size] decimal size) { }

            extension([Price] decimal price)
            {
                public void Put([Size] decimal size) { }
            }
        }

        class C
        {
            void M(string a, string b)
            {
                Read.Value(a).Take(Read.Value(b)); // TU0011
                Read.Value(a).As<Price>().Take(Read.Value(b));
                Read.Value(b).Take(Read.Value(a).As<Price>()); // TU0001
                Read.Value(a).Put(Read.Value(b)); // TU0011
                Read.Value(a).As<Price>().Put(Read.Value(b));
                Read.Value(b).Put(Read.Value(a).As<Price>()); // TU0001
            }
        }
        """);

    [Fact]
    public Task ConstructorsThatCallConstructors() => CheckAsync("""
        class Level
        {
            public Level([Price] decimal price, [Size] decimal size) { }

            public Level(string a, string b)
                : this(Read.Value(a), Read.Value(b)) { } // TU0011

            public Level(string a, string b, int said)
                : this(Read.Value(a).As<Price>(), Read.Value(b)) { }

            public Level(string a, string b, long exchanged)
                : this(Read.Value(b), Read.Value(a).As<Price>()) { } // TU0001
        }

        class Bid : Level
        {
            public Bid(string a, string b)
                : base(Read.Value(a), Read.Value(b)) { } // TU0011

            public Bid(string a, string b, int said)
                : base(Read.Value(a).As<Price>(), Read.Value(b)) { }

            public Bid(string a, string b, long exchanged)
                : base(Read.Value(b), Read.Value(a).As<Price>()) { } // TU0001
        }

        class Ask(string a, string b)
            : Level(Read.Value(a), Read.Value(b)); // TU0011

        class Said(string a, string b)
            : Level(Read.Value(a).As<Price>(), Read.Value(b));

        class Exchanged(string a, string b)
            : Level(Read.Value(b), Read.Value(a).As<Price>()); // TU0001
        """);

    [Fact]
    public Task TupleLiteralsThatGoToDeclaredElements() => CheckAsync("""
        class C
        {
            [Price] decimal price;
            [Size] decimal size;

            [return: Price(Element = "Item1")]
            [return: Size(Element = "Item2")]
            (decimal, decimal) Unsaid(string a, string b) => (Read.Value(a), Read.Value(b)); // TU0011

            [return: Price(Element = "Item1")]
            [return: Size(Element = "Item2")]
            (decimal, decimal) Said(string a, string b) => (Read.Value(a).As<Price>(), Read.Value(b));

            [return: Price(Element = "Item1")]
            [return: Size(Element = "Item2")]
            (decimal, decimal) Exchanged(string a, string b) => (Read.Value(b), Read.Value(a).As<Price>()); // TU0001

            void M(string a, string b)
            {
                (price, size) = (Read.Value(a), Read.Value(b)); // TU0011
                (price, size) = (Read.Value(a).As<Price>(), Read.Value(b));
                (price, size) = (Read.Value(b), Read.Value(a).As<Price>()); // TU0001
            }
        }
        """);

    [Fact]
    public Task TupleLocalsThatGoToDeclaredElements() => CheckAsync("""
        class C
        {
            [Price] decimal price;
            [Size] decimal size;
            [Price(Element = "Item1")] [Size(Element = "Item2")] (decimal, decimal) held;

            [return: Price(Element = "Item1")]
            [return: Size(Element = "Item2")]
            (decimal, decimal) Returned(string a, string b)
            {
                var pair = (Read.Value(a), Read.Value(b));
                return pair; // TU0011
            }

            void Written(string a, string b)
            {
                var pair = (Read.Value(a), Read.Value(b));
                held = pair; // TU0011
            }

            void Deconstructed(string a, string b)
            {
                var pair = (Read.Value(a), Read.Value(b));
                (price, size) = pair; // TU0011
            }

            void Said(string a, string b)
            {
                var pair = (Read.Value(a).As<Price>(), Read.Value(b));
                held = pair;
            }

            void Exchanged(string a, string b)
            {
                var pair = (Read.Value(b), Read.Value(a).As<Price>());
                held = pair; // TU0001
            }
        }
        """);

    [Fact]
    public Task WhatIsWrittenIntoLocalsIsInNoList() => CheckAsync("""
        class C
        {
            [Price] decimal price;
            [Size] decimal size;

            void Assigned(string a, string b)
            {
                var pair = (0m, 0m);
                pair = (Read.Value(a), Read.Value(b));
                price = pair.Item1;
                size = pair.Item2;
            }

            void Elements(string a, string b)
            {
                var pair = (0m, 0m);
                price = pair.Item1;
                size = pair.Item2;
                (pair.Item1, pair.Item2) = (Read.Value(a), Read.Value(b));
            }

            void Parameters(string a, string b)
            {
                Action<decimal, decimal> take = (first, second) =>
                {
                    price = first;
                    size = second;
                    (first, second) = (Read.Value(a), Read.Value(b));
                };
            }

            void Deconstructed(string a, string b)
            {
                var pair = (Read.Value(a), Read.Value(b));
                var (first, second) = pair;
                price = first;
                size = second;
            }
        }
        """);

    [Fact]
    public Task TupleLocalsDeconstructedIntoNestedTargets() => CheckAsync("""
        class C
        {
            [Price] decimal price;
            [Size] decimal size;

            void M(string a, string b)
            {
                var pair = (Read.Value(a), Read.Value(b));
                (_, (price, size)) = (1, pair); // TU0011
            }
        }
        """);

    [Fact]
    public Task NamedParamsOptionalAndNestedArguments() => CheckAsync("""
        class C
        {
            static void Take([Price] decimal price, [Size] decimal size = 0) { }

            static void Many([Size] decimal size, [Price] params decimal[] prices) { }

            static void Prices([Price] params decimal[] prices) { }

            static void List([Price] decimal[] prices) { }

            [return: Size] static decimal Sized([Size] decimal size) => size;

            void M(string a, string b)
            {
                Take(size: Read.Value(b), price: Read.Value(a)); // TU0011
                Take(size: Read.Value(b), price: Read.Value(a).As<Price>());
                Take(price: Read.Value(b), size: Read.Value(a).As<Price>()); // TU0001
                Take(Read.Value(a));
                Take(Read.Value(a), 1);
                Take(1, Read.Value(a));
                Take(Read.Value(a), Sized(Read.Value(b)));
                Prices(Read.Value(a), Read.Value(b));
                List([Read.Value(a), Read.Value(b)]);
                Many(Read.Value(a), Read.Value(b), Read.Value(b)); // TU0011
                Many(Read.Value(a).As<Size>(), Read.Value(b), Read.Value(b));
                Many(Read.Value(a), Read.Value(b).As<Price>(), Read.Value(b).As<Price>());
            }
        }
        """);

    [Fact]
    public Task ArgumentsPassedByReference() => CheckAsync("""
        class C
        {
            static void Take([Price] ref decimal price, [Size] ref decimal size) { }

            void Unsaid(string a, string b)
            {
                var price = Read.Value(a);
                var size = Read.Value(b);
                Take(ref price, ref size); // TU0011
            }

            void Exchanged(string a, string b)
            {
                var price = Read.Value(a);
                var size = Read.Value(b);
                Take(ref size, ref price); // TU0011
            }

            void Said(string a, string b)
            {
                var price = Read.Value(a).As<Price>();
                var size = Read.Value(b);
                Take(ref price, ref size);
            }

            void SaidAndExchanged(string a, string b)
            {
                var price = Read.Value(a).As<Price>();
                var size = Read.Value(b);
                Take(
                    ref size,
                    ref price); // TU0001
            }
        }
        """);

    [Fact]
    public Task APlainNumberWrittenByReferenceStillCounts() => CheckAsync("""
        class C
        {
            [Price] decimal held;

            static void Change(ref decimal number) => number = 1;

            void M(string a)
            {
                var price = Read.Value(a);
                Change(ref price);
                held = price; // TU0002
            }
        }
        """);

    [Fact]
    public Task ParamsOfACollection() => CheckAsync("""
        class C
        {
            static void Many([Size] decimal size, [Price] params List<decimal> prices) { }

            void M(string a, string b)
            {
                Many(Read.Value(a), Read.Value(b), Read.Value(b)); // TU0011
                Many(Read.Value(a).As<Size>(), Read.Value(b), Read.Value(b));
            }
        }
        """);

    [Fact]
    public Task PlacesOfOneUnit() => CheckAsync("""
        sealed class Cost : Per<Price, Size>;

        record Band([Price] decimal Low, [Price] decimal High);

        record Rates([Cost] decimal First, [Per<Price, Size>] decimal Second);

        class C
        {
            void M(string a, string b)
            {
                _ = new Band(Read.Value(a), Read.Value(b));
                _ = new Rates(Read.Value(a), Read.Value(b));
                var low = Read.Value(a);
                var high = Read.Value(b);
                _ = new Band(low, high);
            }
        }
        """);

    [Fact]
    public Task InitializersNameThePlaceBesideTheValue() => CheckAsync("""
        record Level
        {
            [Price] public decimal Price { get; set; }

            [Size] public decimal Size { get; set; }
        }

        class C
        {
            void M(string a, string b)
            {
                var level = new Level { Price = Read.Value(a), Size = Read.Value(b) };
                level = level with { Price = Read.Value(a), Size = Read.Value(b) };
                var price = Read.Value(a);
                var size = Read.Value(b);
                level = new Level { Price = price, Size = size };
            }
        }
        """);

    [Fact]
    public Task ALocalWithAUnitFromAnotherPlaceIsNotOpen() => CheckAsync("""
        record Level([Price] decimal Price, [Size] decimal Size);

        class C
        {
            [Price] decimal held;

            static void Take([Price] decimal price) { }

            void After(string a, string b)
            {
                var price = Read.Value(a);
                var size = Read.Value(b);
                _ = new Level(price, size);
                Take(price);
            }

            void Before(string a, string b)
            {
                var price = Read.Value(a);
                var size = Read.Value(b);
                Take(price);
                _ = new Level(price, size);
            }

            void ExchangedAfter(string a, string b)
            {
                var price = Read.Value(a);
                var size = Read.Value(b);
                _ = new Level(
                    size,
                    price); // TU0001
                Take(price);
            }

            void ExchangedBefore(string a, string b)
            {
                var price = Read.Value(a);
                var size = Read.Value(b);
                Take(price);
                _ = new Level(
                    size,
                    price); // TU0001
            }

            void AnotherListOfOneUnit(string a, string b)
            {
                var price = Read.Value(a);
                var size = Read.Value(b);
                _ = new Level(price, size);
                _ = new Level(price, 1);
            }

            void Written(string a, string b)
            {
                var price = Read.Value(a);
                var size = Read.Value(b);
                _ = new Level(price, size);
                price = held;
            }

            void Added(string a, string b)
            {
                var price = Read.Value(a);
                var size = Read.Value(b);
                _ = new Level(price, size);
                var total = price + held;
            }

            void Said(string a, string b)
            {
                var price = Read.Value(a);
                var size = Read.Value(b);
                _ = new Level(price, size);
                held = price.As<Price>();
            }

            void SaidAtTheRead(string a, string b)
            {
                var price = Read.Value(a).As<Price>();
                var size = Read.Value(b);
                _ = new Level(price, size);
            }
        }
        """);

    [Fact]
    public Task LocalsThatOnlyHaveTheListGetOneError() => CheckAsync("""
        record Level([Price] decimal Price, [Size] decimal Size);

        class C
        {
            [Fee] decimal fee;

            void M(string a, string b)
            {
                var price = Read.Value(a);
                var size = Read.Value(b);
                _ = new Level(price, size); // TU0011
                fee = price * size;
                var cost = price * size;
                fee = cost;
            }

            void Both(string a, string b)
            {
                var price = Read.Value(a);
                var size = Read.Value(b);
                _ = new Level(price, size); // TU0011
                _ = new Level(size, price); // TU0011
            }

            void BuiltFromLocals(string a, string b)
            {
                var price = Read.Value(a);
                var size = Read.Value(b);
                _ = new Level(price * 100, size + size); // TU0011
            }

            void Twice(string a)
            {
                var one = Read.Value(a);
                _ = new Level(one, one); // TU0011
            }

            void Copied(string a)
            {
                var one = Read.Value(a);
                var two = one;
                _ = new Level(one, two); // TU0011
            }

            void Looped(string[] rows)
            {
                var price = 0m;
                var size = 0m;
                foreach (var row in rows)
                {
                    _ = new Level(price, size); // TU0011
                    price = Read.Value(row);
                    size = Read.Value(row);
                }
            }
        }
        """);

    [Fact]
    public Task ContainersAndTuplesCountWithEachUnit() => CheckAsync("""
        class C
        {
            static void Lists([Price] List<decimal> prices, [Size] List<decimal> sizes) { }

            static void Pairs([Price(Element = "Item1")] [Size(Element = "Item2")] (decimal, decimal) pair) { }

            void M(string[] a, string[] b)
            {
                var prices = a.Select(Read.Value).ToList();
                var sizes = b.Select(Read.Value).ToList();
                Lists(prices, sizes); // TU0011

                var pair = (Read.Value(a[0]), Read.Value(b[0]));
                Pairs(pair); // TU0011
            }
        }
        """);

    [Fact]
    public Task ARefusedContainerThatIsCopiedIntoStaysQuiet() => CheckAsync("""
        class C
        {
            static void Lists([Price] decimal[] prices, [Size] decimal[] sizes) { }

            void M(string[] a, string[] b)
            {
                var prices = new decimal[2];
                var sizes = new decimal[2];
                Array.Copy(a.Select(Read.Value).ToArray(), prices, 1);
                Array.Copy(b.Select(Read.Value).ToArray(), sizes, 1);
                Lists(prices, sizes); // TU0011
            }
        }
        """);

    [Fact]
    public Task AConvertedTupleLiteralIsPartOfTheListOfItsCall() => CheckAsync("""
        class C
        {
            static void Take(
                [Price(Element = "Item1")] [Price(Element = "Item2")] (decimal, decimal)? prices,
                [Size] decimal size) { }

            void M(string a, string b)
            {
                Take((Read.Value(a), Read.Value(a)), Read.Value(b)); // TU0011
                Take((Read.Value(a), Read.Value(a)), Read.Value(b).As<Size>());
            }
        }
        """);

    [Fact]
    public async Task ThreeUnits()
    {
        const string source = """
            record Level([Price] decimal Price, [Size] decimal Size, [Fee] decimal Fee);

            class C
            {
                void M(string a, string b, string c)
                {
                    _ = new Level(ARGUMENTS);
                }
            }
            """;
        string[] units = ["Price", "Size", "Fee"];
        string[] read = ["Read.Value(a)", "Read.Value(b)", "Read.Value(c)"];
        static string Written(IEnumerable<string> arguments) => source.Replace("ARGUMENTS", string.Join(", ", arguments));
        string Said(int i) => read[i] + ".As<" + units[i] + ">()";

        Assert.Equal("TU0011", Assert.Single(await Analysis.DiagnoseAsync(Units + Written(read))).Id);
        for (var one = 0; one < units.Length; one++)
        {
            var oneSaid = read.Select((value, i) => i == one ? Said(i) : value);
            Assert.Equal("TU0011", Assert.Single(await Analysis.DiagnoseAsync(Units + Written(oneSaid))).Id);
        }

        for (var open = 0; open < units.Length; open++)
        {
            var twoSaid = read.Select((value, i) => i == open ? value : Said(i)).ToArray();
            Assert.Empty(await Analysis.DiagnoseAsync(Units + Written(twoSaid)));
            for (var first = 0; first < units.Length; first++)
            {
                for (var second = first + 1; second < units.Length; second++)
                {
                    var exchanged = twoSaid.ToArray();
                    (exchanged[first], exchanged[second]) = (exchanged[second], exchanged[first]);
                    var all = await Analysis.DiagnoseAsync(Units + Written(exchanged));
                    Assert.True(all.Length > 0 && all.All(error => error.Id == "TU0001"), Written(exchanged));
                }
            }
        }
    }

    [Fact]
    public async Task ARefusedListThatStaysMixedIsReportedOnce()
    {
        var all = await Analysis.DiagnoseAsync(Units + """
            class C
            {
                static void Three([Price] decimal price, [Size] decimal size, [Price] decimal more) { }

                void M(string a)
                {
                    var price = Read.Value(a);
                    Three(price, Read.Value(a), Read.Value(a));
                }
            }
            """);

        Assert.Equal("TU0011", Assert.Single(all).Id);
    }

    [Theory]
    [InlineData(
        "Take(price, size)",
        "'price' and 'size' have no unit of their own and go to different units here: Price and Size. Give the numbers of all but one unit their .As<...>().")]
    [InlineData(
        "Three(price, size, more)",
        "Numbers without a unit of their own go to different units here: Price ('price' and 'more') and Size ('size'). Give the numbers of all but one unit their .As<...>().")]
    [InlineData(
        "Take(price, price)",
        "'price' has no unit of its own and goes to different units here: Price and Size. Give the numbers of all but one unit their .As<...>().")]
    public async Task TheMessageNamesTheNumbersAndTheUnits(string call, string message)
    {
        var all = await Analysis.DiagnoseAsync(Units + $$"""
            class C
            {
                static void Take([Price] decimal price, [Size] decimal size) { }

                static void Three([Price] decimal price, [Size] decimal size, [Price] decimal more) { }

                void M(string a)
                {
                    var price = Read.Value(a);
                    var size = Read.Value(a);
                    var more = Read.Value(a);
                    {{call}};
                }
            }
            """);

        Assert.Equal(message, Assert.Single(all).GetMessage(CultureInfo.InvariantCulture));
    }
}
