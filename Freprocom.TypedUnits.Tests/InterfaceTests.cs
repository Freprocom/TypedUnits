using System.Globalization;
using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>Members take their units from the interface members they implement.</summary>
public sealed class InterfaceTests
{
    [Fact]
    public Task AnImplementationTakesTheUnits() => Analysis.CheckAsync("""
        interface IRoute
        {
            [Metre] double Length { get; set; }
            [return: Second] double Time([Metre] double distance);
            double this[[Count<Row>] int row] { get; }
        }

        class Implicit : IRoute
        {
            public double Length { get; set; }
            public double this[int row] => row + Length; // TU0001
            public double Time(double distance)
            {
                Length = distance;
                return distance; // TU0001
            }

            void M([Second] double s, [Metre] double m)
            {
                Length = s; // TU0001
                _ = Time(s); // TU0001
                s = Time(m);
                _ = this[m > 0 ? 1 : 2];
            }
        }

        class Explicit : IRoute
        {
            double IRoute.Length { get => 0; set => _ = value + Metres; }
            double IRoute.this[int row] => 0;
            double IRoute.Time(double distance) => distance; // TU0001

            [Metre] double Metres;
        }

        abstract class Base : IRoute
        {
            public abstract double Length { get; set; }
            public abstract double this[int row] { get; }
            public abstract double Time(double distance);
        }

        class Derived : Base
        {
            public override double Length { get; set; }
            public override double this[int row] => 0;
            public override double Time(double distance) => distance; // TU0001
        }

        interface ITrip<T>
        {
            [Metre] T Length { get; }
        }

        record Trip(double Length) : ITrip<double>;

        class C
        {
            void M([Second] double s, [Metre] double m, Trip trip)
            {
                _ = new Trip(m);
                _ = new Trip(s); // TU0001
                s = trip.Length; // TU0001
            }
        }
        """);

    [Fact]
    public Task AnOwnUnitThatDiffersIsReportedOnTheName() => Analysis.CheckAsync("""
        interface IRoute
        {
            [Metre] double Length { get; }
            [return: Second] double Time([Metre] double distance);
            void Take([Plain] double share);
            void Open(double anything);
        }

        class Wrong : IRoute
        {
            [Second] public double Length => 0; // TU0001
            [return: Metre] public double Time(double distance) => 0; // TU0001
            public void Take([Metre] double share) { } // TU0001
            public void Open([Metre] double anything) { }
        }

        class Right : IRoute
        {
            [Metre] public double Length => 0;
            [return: Second] public double Time([Metre] double distance) => 0;
            public void Take([Plain] double share) { }
            public void Open(double anything) { }
        }

        class Explicit : IRoute
        {
            [Second] double IRoute.Length => 0; // TU0001
            double IRoute.Time([Second] double distance) => 0; // TU0001
            void IRoute.Take(double share) { }
            void IRoute.Open(double anything) { }
        }

        abstract class Base
        {
            [Metre] public abstract double Length { get; }
            public abstract void Take([Metre] double x);
        }

        abstract class Middle : Base
        {
            public override double Length => 0;
        }

        class Derived : Middle
        {
            [Second] public override double Length => 0; // TU0001
            public override void Take([Second] double x) { } // TU0001
        }

        interface ILength
        {
            [Metre] double Length { get; }
        }

        record Measured([Second] double Length) : ILength; // TU0001
        """);

    [Fact]
    public async Task TheMessageNamesBothDeclarations()
    {
        var diagnostic = Assert.Single(await Analysis.DiagnoseAsync("""
            interface IShape
            {
                [Metre] double Reach { get; }
            }

            class Circle : IShape
            {
                [Second] public double Reach => 0;
            }
            """));

        Assert.Equal(
            "property 'Circle.Reach' is Second (Test.cs:8), but property 'IShape.Reach' is Metre (Test.cs:3)",
            diagnostic.GetMessage(CultureInfo.InvariantCulture));
    }

    [Fact]
    public Task AnInterfaceOfAnotherAssemblyGivesItsUnits() => Analysis.CheckAsync(
        """
        class C : IMeasured
        {
            public void Take(double length) => length += Seconds; // TU0001

            [Second] double Seconds;
        }
        """,
        Analysis.Library("Measures", """
            public sealed class Metre2 : Freprocom.TypedUnits.Unit;

            public interface IMeasured
            {
                void Take([Metre2] double length);
            }
            """));
}
