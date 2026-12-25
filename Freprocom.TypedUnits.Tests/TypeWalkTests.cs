using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>Where a type is looked into for a unit, and where a unit is written, also where there is little to find.</summary>
public sealed class TypeWalkTests
{
    /// <summary>A call with one type parameter gives its unit to the local it fills.</summary>
    [Fact]
    public Task ACallWithOneTypeParameterGivesALocalItsUnit() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] decimal width)
            {
                var filled = new decimal[3];
                Array.Fill(filled, width);
                Take(filled[0]); // TU0001
            }

            void Take([Second] decimal value) { }
        }
        """);

    /// <summary>A type without type arguments can list numbers.</summary>
    [Fact]
    public Task AListTypeWithoutTypeArguments() => Analysis.CheckAsync("""
        sealed class Readings : List<decimal>;

        sealed class Box<T>(T value)
        {
            public T Value = value;
        }

        class C
        {
            void M([Metre] decimal width)
            {
                var readings = new Readings { width };
                Take(readings[0]); // TU0001
                var box = new Box<Readings>(readings);
                Take(box.Value[0]); // TU0001
            }

            void Take([Second] decimal value) { }
        }
        """);

    [Fact]
    public Task AnExactUnitInAFloatingTypeThatListsOrHoldsIt() => Analysis.CheckAsync("""
        [Exact] sealed class Usd : Unit;

        sealed class Box<T>
        {
            public T Value = default!;
        }

        class C
        {
            [Usd] List<double> listed = []; // TU0008
            [Usd] double[] array = []; // TU0008
            [Usd] IEnumerable<double> sequence = []; // TU0008
            [Usd(Element = "Item1")] (double, int) pair; // TU0008

            void Field([Usd] Box<double> box) => _ = box.Value; // TU0008
        }

        sealed class Wallet<T>
        {
            [Usd] public T Balance = default!;
            [Usd] public T Credit { get; set; } = default!;
            [return: Usd] public T Total() => Balance;
            public void Pay([Usd] T amount) { }
        }

        class D
        {
            void M(Wallet<double> wallet)
            {
                _ = wallet.Balance; // TU0008
                _ = wallet.Credit; // TU0008
                _ = wallet.Total(); // TU0008
                wallet.Pay(0); // TU0008
            }
        }
        """);

    /// <summary>The type parameter may be any of the elements of a tuple or of the type arguments.</summary>
    [Fact]
    public Task ATypeParameterAfterTheFirstPlace() => Analysis.CheckAsync("""
        sealed class Box<T>(T value)
        {
            public T Value = value;
            public (int Count, T Held) Pair => (0, Value);
            public Dictionary<int, T> Map => new() { [0] = Value };
        }

        class C
        {
            void M([Metre] decimal width)
            {
                var box = new Box<decimal>(width);
                var pair = box.Pair;
                Take(pair.Held); // TU0001
                Take(box.Map[0]); // TU0001
            }

            void Take([Second] decimal value) { }
        }
        """);

    [Fact]
    public Task ACommentThatGivesAReasonWithoutASpaceAfterTheColon() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] decimal width)
            {
                _ = width.As<Second>(); //Unit change:measured in light
                _ = width.As<Second>(); // TU0005
            }
        }
        """);

    [Fact]
    public Task UnitsWithOtherExponentsDiffer() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] decimal width) => Take(width * width); // TU0001

            void Take([Metre] decimal value) { }
        }
        """);
}
