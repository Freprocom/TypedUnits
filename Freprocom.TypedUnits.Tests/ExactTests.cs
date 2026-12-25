using System.Globalization;
using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>A quantity of an exact unit is never in a floating type.</summary>
public sealed class ExactTests
{
    private const string Units = """
        [Exact] sealed class Usd : Unit;
        sealed class Share : Unit;
        [Exact] sealed class Price : Per<Metre, Share>;

        """;

    [Fact]
    public Task Declarations() => Analysis.CheckAsync(Units + """
        class C
        {
            [Usd] double cash; // TU0008
            [Usd] decimal exact;
            [Usd] long cents;
            [Usd] double? maybe; // TU0008
            [Usd] float[] many = []; // TU0008
            [Usd] List<Half> halves = []; // TU0008
            [Usd] System.Runtime.InteropServices.NFloat native; // TU0008
            [Usd] Dictionary<double, decimal> byStrike = [];
            [Usd] Dictionary<int, double> byId = []; // TU0008
            [Per<Usd, Share>] double price; // TU0008
            [Per<Share, Usd>] double inverse; // TU0008
            [Per<Usd, Usd>] double ratio;
            [Price] double named; // TU0008
            [Price] decimal namedExact;
            [Metre] double length;

            [Usd] double Cash { get; set; } // TU0008
            [Usd] decimal Exact { get; set; }
            [Usd] double this[int i] => 0; // TU0008
            decimal this[[Usd] double i] => 0; // TU0008

            [return: Usd]
            double Total() => 0; // TU0008

            [return: Usd]
            decimal ExactTotal() => 0;

            [return: Usd]
            Task<double> Later() => Task.FromResult(0.0); // TU0008

            void Take([Usd] double amount) { } // TU0008

            C([Usd] double opening) { } // TU0008

            delegate void Paid([Usd] double amount); // TU0008

            void Body()
            {
                void Local([Usd] double amount) { } // TU0008
                Func<double, double> same = ([Usd] double amount) => amount; // TU0008
            }
        }

        record Order([Usd] double Amount, [Usd] decimal Fee); // TU0008

        interface IPays
        {
            [Usd] double Due { get; } // TU0008
            void Pay([Usd] double amount); // TU0008
        }

        class Pays : IPays
        {
            public double Due => 0;
            public void Pay(double amount) { }
        }

        interface IHolds<T>
        {
            [Usd] T Held { get; }
        }

        class Holds : IHolds<double>
        {
            public double Held => 0; // TU0008
        }

        static class Extensions
        {
            extension([Usd] double amount) // TU0008
            {
                public bool Any() => true;
            }
        }
        """);

    [Fact]
    public Task Conversions() => Analysis.CheckAsync(Units + """
        class C
        {
            static void Take(double plain) { }

            void M(
                [Usd] decimal profit,
                [Usd] decimal capital,
                [Usd] long cents,
                [Usd] long[] all,
                [Per<Usd, Share>] decimal price,
                [Share] decimal shares,
                [Metre] long metres)
            {
                _ = (double)(profit / capital);
                _ = (double)profit / // TU0008
                    (double)capital; // TU0008
                _ = (float)(price * shares); // TU0008
                _ = (double)price; // TU0008
                _ = (double)shares;
                _ = (double)metres;
                _ = (decimal)cents;
                _ = (int)profit;
                _ = cents * 0.01; // TU0008
                Take(cents); // TU0008
                Take(Math.Sqrt(metres));
                _ = Convert.ToDouble(profit); // TU0008
                _ = decimal.ToDouble(profit); // TU0008
                _ = double.CreateChecked(cents); // TU0008
                _ = Convert.ToInt64(profit) + cents;
                _ = all.Average(); // TU0008
                _ = all.Average(one => one); // TU0008
                _ = all.Sum() + cents;
                _ = all.Sum(one => (double)one); // TU0008
                var total = 0.0;
                foreach (var one in all)
                {
                    total += one; // TU0008
                }

                foreach (double one in all) // TU0008
                {
                }

                double later;
                later = cents; // TU0008
                double first = cents; // TU0008
                _ = 100L.As<Usd>();
                _ = 1.5.As<Usd>(); // TU0008
                double amount = 2;
                _ = amount.As<Usd>(); // TU0008
                _ = amount.As<Price>(); // TU0008
                _ = amount.As<Metre>();
                _ = profit.As<Usd>();
            }

            void Once([Usd] double reported) // TU0008
            {
                var copy = reported;
                copy += reported;
                _ = (float)copy;
                _ = reported.As<Usd>() * 2;
                Take(reported);
            }
        }
        """);

    [Fact]
    public async Task TheMessageNamesTheExactUnit()
    {
        var diagnostic = Assert.Single(await Analysis.DiagnoseAsync("""
            [Exact] sealed class Usd : Unit;
            sealed class Share : Unit;
            record Order([Per<Usd, Share>] decimal Price);
            class C
            {
                double M(Order order) => (double)order.Price;
            }
            """));

        Assert.Equal(
            "'order.Price' is Usd/Share in a double, but Usd is exact (Test.cs:1). Use decimal or an integer.",
            diagnostic.GetMessage(CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task OfTwoExactUnitsTheOneAboveTheLineIsNamed()
    {
        var diagnostic = Assert.Single(await Analysis.DiagnoseAsync("""
            [Exact] sealed class Usd : Unit;
            [Exact] sealed class Share : Unit;
            record Order([Per<Usd, Share>] double Price);
            """));

        Assert.Equal(
            "parameter 'Price' is Usd/Share in a double, but Usd is exact (Test.cs:1). Use decimal or an integer.",
            diagnostic.GetMessage(CultureInfo.InvariantCulture));
    }

    [Fact]
    public Task AnExactUnitOfAnotherAssembly() => Analysis.CheckAsync(
        """
        class C
        {
            [Money] double held; // TU0008

            double M(Account account) => (double)account.Balance; // TU0008
        }
        """,
        Analysis.Library("Money", """
            [Freprocom.TypedUnits.Exact] public sealed class Money : Freprocom.TypedUnits.Unit;

            public sealed class Account
            {
                [Money] public decimal Balance;
            }
            """));

    [Fact]
    public Task ATypeArgumentMakesADeclarationFloating() => Analysis.CheckAsync(Units + """
        class Box<T> where T : struct
        {
            [Usd] public T Value;
            [Usd] public T Held { get; set; }
            [Usd] public List<T> All = [];
            [Metre] public T Length;

            [return: Usd]
            public T Get() => Value;

            public void Put([Usd] T amount) => Value = amount;

            public T this[[Usd] T key] => key;
        }

        class Made<T>([Usd] T opening);

        static class Makes
        {
            [return: Usd]
            public static T Pass<T>([Usd] T amount) => amount;
        }

        class C
        {
            void M(Box<double> box, Box<decimal> exact, Box<float> single, [Usd] decimal cash)
            {
                var a = box.Value; // TU0008
                var b = box.Held; // TU0008
                var c = box.All; // TU0008
                var d = box.Length;
                var e = box.Get(); // TU0008
                box.Put(default); // TU0008
                var f = box[1.0]; // TU0008
                var g = new Made<double>(1.0); // TU0008
                var h = Makes.Pass(1.0); // TU0008
                var i = single.Value; // TU0008
                var j = a + b;
                var name = nameof(box.Value);

                var k = exact.Value + exact.Held + exact.Get() + Makes.Pass(cash);
                var keyed = exact[cash];
                exact.Put(k);
                var l = new Made<decimal>(k);
            }
        }
        """);

    /// <summary>Its targets are all floating and its values exact, under every compound operator.</summary>
    [Fact]
    public async Task CompoundAssignmentsIntoFloatingTypes()
    {
        var source = Units + """
            struct Sum
            {
                public static Sum operator +(Sum sum, double added) => sum;
                public static Sum operator -(Sum sum, double added) => sum;
            }

            sealed class Own
            {
                public double Value;
                public void operator +=(double added) => Value += added;
            }

            sealed class Box<T>
            {
                public T Held = default!;
                public T Total { get; set; } = default!;
            }

            class C
            {
                double field;
                double Property { get; set; }
                [Usd] long Cents { get; set; }

                void M(
                    [Usd] long cents, [Usd] int count, [Usd] int? maybeCount, [Usd] long[] all, [Usd] List<int> one,
                    [Usd] byte small, [Metre] double meters, double given, Box<double> box, Box<double> holder, Own own, bool flag)
                {
                    double d = 0;
                    float f = 0;
                    double? maybe = 0;
                    var doubles = new double[1];
                    var floats = new float[1];
                    var list = new List<double> { 0 };
                    var pair = (Sum: 0.0, Count: 0);
                    Span<double> span = stackalloc double[1];
                    var accumulator = new Sum();
                    Half half = default;
                    System.Runtime.InteropServices.NFloat native = 0;
                        d += cents; // TU0008
                        d += count; // TU0008
                        d -= cents; // TU0008
                        d -= count; // TU0008
                        d *= cents; // TU0008
                        d *= count; // TU0008
                        d /= cents; // TU0008
                        d /= count; // TU0008
                        d %= cents; // TU0008
                        d %= count; // TU0008
                        f += cents; // TU0008
                        f += count; // TU0008
                        f -= cents; // TU0008
                        f -= count; // TU0008
                        f *= cents; // TU0008
                        f *= count; // TU0008
                        f /= cents; // TU0008
                        f /= count; // TU0008
                        f %= cents; // TU0008
                        f %= count; // TU0008
                        field += cents; // TU0008
                        field += count; // TU0008
                        field -= cents; // TU0008
                        field -= count; // TU0008
                        field *= cents; // TU0008
                        field *= count; // TU0008
                        field /= cents; // TU0008
                        field /= count; // TU0008
                        field %= cents; // TU0008
                        field %= count; // TU0008
                        Property += cents; // TU0008
                        Property += count; // TU0008
                        Property -= cents; // TU0008
                        Property -= count; // TU0008
                        Property *= cents; // TU0008
                        Property *= count; // TU0008
                        Property /= cents; // TU0008
                        Property /= count; // TU0008
                        Property %= cents; // TU0008
                        Property %= count; // TU0008
                        doubles[0] += cents; // TU0008
                        doubles[0] += count; // TU0008
                        doubles[0] -= cents; // TU0008
                        doubles[0] -= count; // TU0008
                        doubles[0] *= cents; // TU0008
                        doubles[0] *= count; // TU0008
                        doubles[0] /= cents; // TU0008
                        doubles[0] /= count; // TU0008
                        doubles[0] %= cents; // TU0008
                        doubles[0] %= count; // TU0008
                        floats[0] += cents; // TU0008
                        floats[0] += count; // TU0008
                        floats[0] -= cents; // TU0008
                        floats[0] -= count; // TU0008
                        floats[0] *= cents; // TU0008
                        floats[0] *= count; // TU0008
                        floats[0] /= cents; // TU0008
                        floats[0] /= count; // TU0008
                        floats[0] %= cents; // TU0008
                        floats[0] %= count; // TU0008
                        list[0] += cents; // TU0008
                        list[0] += count; // TU0008
                        list[0] -= cents; // TU0008
                        list[0] -= count; // TU0008
                        list[0] *= cents; // TU0008
                        list[0] *= count; // TU0008
                        list[0] /= cents; // TU0008
                        list[0] /= count; // TU0008
                        list[0] %= cents; // TU0008
                        list[0] %= count; // TU0008
                        pair.Sum += cents; // TU0008
                        pair.Sum += count; // TU0008
                        pair.Sum -= cents; // TU0008
                        pair.Sum -= count; // TU0008
                        pair.Sum *= cents; // TU0008
                        pair.Sum *= count; // TU0008
                        pair.Sum /= cents; // TU0008
                        pair.Sum /= count; // TU0008
                        pair.Sum %= cents; // TU0008
                        pair.Sum %= count; // TU0008
                        maybe += cents; // TU0008
                        maybe += count; // TU0008
                        maybe -= cents; // TU0008
                        maybe -= count; // TU0008
                        maybe *= cents; // TU0008
                        maybe *= count; // TU0008
                        maybe /= cents; // TU0008
                        maybe /= count; // TU0008
                        maybe %= cents; // TU0008
                        maybe %= count; // TU0008
                        given += cents; // TU0008
                        given += count; // TU0008
                        given -= cents; // TU0008
                        given -= count; // TU0008
                        given *= cents; // TU0008
                        given *= count; // TU0008
                        given /= cents; // TU0008
                        given /= count; // TU0008
                        given %= cents; // TU0008
                        given %= count; // TU0008
                        box.Held += cents; // TU0008
                        box.Held += count; // TU0008
                        box.Held -= cents; // TU0008
                        box.Held -= count; // TU0008
                        box.Held *= cents; // TU0008
                        box.Held *= count; // TU0008
                        box.Held /= cents; // TU0008
                        box.Held /= count; // TU0008
                        box.Held %= cents; // TU0008
                        box.Held %= count; // TU0008
                        span[0] += cents; // TU0008
                        span[0] += count; // TU0008
                        span[0] -= cents; // TU0008
                        span[0] -= count; // TU0008
                        span[0] *= cents; // TU0008
                        span[0] *= count; // TU0008
                        span[0] /= cents; // TU0008
                        span[0] /= count; // TU0008
                        span[0] %= cents; // TU0008
                        span[0] %= count; // TU0008
                        d += cents * 2; // TU0008
                        d += all[0]; // TU0008
                        d += one.Sum(); // TU0008
                        maybe += maybeCount; // TU0008
                        d += (short)1 + count; // TU0008
                        meters += cents; // TU0008
                        accumulator += cents; // TU0008
                        accumulator -= count; // TU0008
                        own += cents; // TU0008
                        own.Value += count; // TU0008
                        holder.Total += cents; // TU0008
                        checked { d += cents; } // TU0008
                        d += Cents; // TU0008
                        d += flag ? count : 0; // TU0008
                        d += -cents; // TU0008
                        d += count++; // TU0008
                        half += small; // TU0008
                        native += cents; // TU0008
                }
            }
            """;
        var reported = (await Analysis.DiagnoseAsync(source))
            .Where(diagnostic => diagnostic.Id == "TU0008")
            .Select(diagnostic => diagnostic.Location.GetLineSpan().StartLinePosition.Line)
            .ToHashSet();

        var unreported = source.Split('\n')
            .Select((text, line) => (text, line))
            .Where(written => written.text.TrimEnd().EndsWith("// TU0008", StringComparison.Ordinal) && !reported.Contains(written.line))
            .Select(written => written.text.Trim());
        Assert.Empty(unreported);
    }
}
