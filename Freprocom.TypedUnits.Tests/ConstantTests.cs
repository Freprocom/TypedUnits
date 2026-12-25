using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>A constant that the user names has the unit it declares, or none.</summary>
public sealed class ConstantTests
{
    [Fact]
    public Task AConstFieldWithoutAUnitIsAPlainNumber() => Analysis.CheckAsync("""
        static class Limits
        {
            public const int Drain = 5;
            public const int Zero = 0;
            public const int Sum = 2 + 3;
            [Metre] public const int Reach = 4;
        }

        class C
        {
            [Metre] int length = Limits.Drain; // TU0002

            static void Take([Metre] int metres) { }

            void M([Metre] int m, int p, int flag)
            {
                Take(Limits.Drain); // TU0002
                Take(Limits.Zero); // TU0002
                Take(Limits.Sum); // TU0002
                Take(Limits.Reach);
                _ = m > Limits.Zero; // TU0002
                m += Limits.Drain; // TU0002
                m *= Limits.Drain;
                m = m * Limits.Drain / Limits.Sum;
                Take(Limits.Drain * m);
                _ = p + Limits.Drain;
                switch (m)
                {
                    case Limits.Drain: // TU0002
                        break;
                }

                var copy = Limits.Drain;
                Take(copy); // TU0002
                const int local = Limits.Drain;
                Take(local); // TU0002
            }

            void Default([Metre] int m = Limits.Drain) { } // TU0002
        }
        """);

    [Fact]
    public Task LiteralsAndTheBaseLibrarysConstantsFitEverything() => Analysis.CheckAsync("""
        enum Side { Buy, Sell }

        class C
        {
            [Metre] const int Reach = 4;
            static void Take([Metre] double metres) { }

            void M([Metre] double m)
            {
                Take(0);
                Take(2 + 3 * 4);
                Take(default);
                Take((int)Side.Sell);
                Take(int.MaxValue);
                Take((double)decimal.Zero);
                Take(Math.PI);
                Take(double.NaN);
                const int five = 5;
                const int ten = five + 5;
                Take(five);
                Take(ten);
                const int far = Reach;
                Take(far);
                _ = m > five;
            }
        }
        """);
}
