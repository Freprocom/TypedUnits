using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>Places that declare a unit and are given a value.</summary>
public sealed class TargetTests
{
    [Fact]
    public Task Assignment() => Analysis.CheckAsync("""
        class C
        {
            [Metre] double distance;
            double free;

            void M([Metre] double metres, [Second] double seconds, double plain)
            {
                distance = metres;
                distance = 3;
                free = seconds;
                distance = seconds; // TU0001
                distance = plain; // TU0002
            }
        }
        """);

    [Fact]
    public Task FieldAndPropertyInitializer() => Analysis.CheckAsync("""
        class C
        {
            [return: Second] static double Timeout() => 1;
            static double Unknown() => 1;

            [Second] double right = Timeout();
            [Metre] double constant = 5;
            [Metre] double wrong = Timeout(); // TU0001
            [Metre] double Plain { get; } = Unknown(); // TU0002
            [Metre] double[] array = new double[4];
            [Metre] List<double> list = new();
            [Metre] List<double> empty = [];
        }
        """);

    [Fact]
    public Task Argument() => Analysis.CheckAsync("""
        class C
        {
            C([Metre] double metres = 0) { }

            static void Take([Metre] double metres) { }

            void M([Metre] double metres, [Second] double seconds, double plain)
            {
                Take(metres);
                Take(2);
                Take(seconds); // TU0001
                Take(plain); // TU0002
                _ = new C(seconds); // TU0001
            }
        }
        """);

    [Fact]
    public Task Return() => Analysis.CheckAsync("""
        class C
        {
            [Metre] double held;

            [return: Metre] double Right() => held;
            [return: Second] double Wrong() => held; // TU0001

            [Second] double Time => held; // TU0001

            [Second]
            double Other
            {
                get { return held; } // TU0001
                set { held = value; } // TU0001
            }

            [return: Metre] async Task<double> Later([Second] double seconds)
            {
                await Task.Yield();
                return seconds; // TU0001
            }

            [return: Metre] IEnumerable<double> Many(double plain)
            {
                yield return held;
                yield return plain; // TU0002
            }
        }
        """);

    [Fact]
    public Task LambdaAndLocalFunctionReturns() => Analysis.CheckAsync("""
        class C
        {
            [return: Metre] double M([Metre] double metres, [Second] double seconds)
            {
                var right = [return: Second] () => seconds;
                var wrong = [return: Second] () => metres; // TU0001

                [return: Metre] double Local() => seconds; // TU0001

                double Silent() => seconds;
                return metres;
            }
        }
        """);

    [Fact]
    public Task OutArgument() => Analysis.CheckAsync("""
        class C
        {
            static void Read([Metre] out double metres) => metres = 1;
            static void Use([Second] double seconds) { }

            [Metre] double distance;
            [Second] double time;

            void M([Metre] Dictionary<string, double> distances)
            {
                Read(out distance);
                Read(out var fresh);
                Use(fresh); // TU0001
                Read(out time); // TU0001
                if (distances.TryGetValue("a", out var found))
                {
                    Use(found); // TU0001
                }
            }
        }
        """);

    [Fact]
    public Task Override() => Analysis.CheckAsync("""
        abstract class Base
        {
            [Metre] public abstract double Length { get; set; }
            [return: Metre] public abstract double Scale([Second] double seconds);
        }

        sealed class Derived : Base
        {
            public override double Length { get; set; }

            public override double Scale(double seconds) => seconds; // TU0001

            void M([Second] double time)
            {
                Length = time; // TU0001
                Length = Scale(time);
                Scale(Length); // TU0001
            }
        }
        """);

    [Fact]
    public Task RecordPositionalProperty() => Analysis.CheckAsync("""
        record Trip([Metre] double Length, [Second] double Time);

        class C
        {
            void M(Trip trip, [Metre] double metres)
            {
                metres = trip.Length;
                _ = trip with { Length = metres };
                metres = trip.Time; // TU0001
                _ = trip with { Time = metres }; // TU0001
                _ = new Trip(trip.Time, trip.Time); // TU0001
            }
        }
        """);

    [Fact]
    public Task UnitsFromAnotherAssembly() => Analysis.CheckAsync(
        """
        class C
        {
            void M(Far far)
            {
                far.Take(far.Length);
                far.Take(far.Time); // TU0001
                far.Length = far.Time; // TU0001
                var sum = far.Pair.Metres + far.Pair.Seconds; // TU0001
            }
        }
        """,
        Analysis.Library("Elsewhere", """
            using Freprocom.TypedUnits;

            public sealed class Length : Unit;
            public sealed class Duration : Unit;
            public record Pair([property: Length] double Metres, [Duration] double Seconds);

            public class Far
            {
                [Length] public double Length { get; set; }
                [Duration] public double Time { get; }
                public Pair Pair { get; } = new(1, 2);
                public void Take([Length] double length) { }
            }
            """));
}
