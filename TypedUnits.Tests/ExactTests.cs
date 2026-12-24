using System.Globalization;
using Xunit;

namespace TypedUnits.Tests;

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
            [TypedUnits.Exact] public sealed class Money : TypedUnits.Unit;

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
}
