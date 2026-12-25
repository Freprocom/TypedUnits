using System.Globalization;
using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>Numbers without a unit at the boundaries of an assembly that uses StrictUnits, and <c>Plain</c>.</summary>
public sealed class StrictTests
{
    [Fact]
    public Task FieldsAndProperties() => Analysis.CheckAsync("""
        [assembly: StrictUnits]

        public enum Side { Buy = 1, Sell }

        public class Shown
        {
            public const int Size = 4; // TU0003
            [Count<Row>] public const int Sized = 4;
            public int Field; // TU0003
            protected long Protected; // TU0003
            protected internal float Both; // TU0003
            internal int Inside;
            private protected int Near;
            private int _hidden;
            public double Property { get; set; } // TU0003
            [Metre] public double Length { get; set; }
            [Plain] public double Share { get; set; }
            public int? Maybe { get; } // TU0003
            public double[]? Many; // TU0003
            public (int, string) Pair; // TU0003
            public List<double>? List; // TU0003
            public Task<int>? Later; // TU0003
            public IEnumerable<decimal>? Sequence; // TU0003
            public Dictionary<string, List<nint>>? Nested; // TU0003
            public Func<double, int>? Function;
            public string Text = "";
            public char Letter;
            public bool Flag;
            public Side Side;
            public List<string> Names = [];
            public event Action<int>? Changed;
            public int this[int index] => index; // TU0003
            [Metre] public double this[[Count<Row>] long row] => 0;
            [Metre] public double this[[Count<Row>] int row, int column] => 0; // TU0003

            internal class Inner
            {
                public int Unseen;
            }

            protected class Nest
            {
                public int Seen; // TU0003
            }

            void Keep() => _hidden = Inside + Near;
        }

        class Hidden
        {
            public int Field;
            public double Property { get; set; }
        }
        """);

    [Fact]
    public Task Records() => Analysis.CheckAsync("""
        [assembly: StrictUnits]

        record Kept(int Count, [Count<Row>] int Rows) // TU0003
        {
            private double _cache; // TU0003
            double Other { get; set; } // TU0003
            void Use(int x) => _cache = x;
        }

        public record Open(
            int Count, // TU0003
            [property: Metre] double OnProperty, // TU0003
            string Name);

        record Hidden([property: Metre] double Length, [Second] double Time);

        record struct Value(long Ticks); // TU0003

        public record Body(int Given) // TU0003
        {
            [Count<Row>] public int Given { get; } = Given; // TU0002
        }

        record Base([Metre] double Size);

        record Derived(double Size) : Base(Size); // TU0002
        """);

    [Fact]
    public Task MethodsConstructorsOperatorsAndDelegates() => Analysis.CheckAsync("""
        [assembly: StrictUnits]

        public delegate void Took(
            int count, // TU0003
            [Metre] double length);
        public delegate int Gives(); // TU0003
        [return: Plain] public delegate int GivesPlain();
        delegate int Own(int x);

        public class C
        {
            public C(int size) { } // TU0003
            public C([Count<Row>] long size) { }
            public int Get() => 1; // TU0003
            [return: Plain] public double Ratio([Plain] double share) => share;
            public void Put(double x) { } // TU0003
            public void Out(out decimal x) => x = 0; // TU0003
            public void All(params int[] xs) { } // TU0003
            public static C operator +(C c, int by) => c; // TU0003
            public static explicit operator double(C c) => 0; // TU0003
            public static void Extend(this_ c) { }
            public T Generic<T>(T value) => value;
            public void Same([Same] int a, [Same] int b) { }
            internal int Inside(int x) => x;
            private int Own(int x) => x;
            public void Body()
            {
                int Local(int x) => x;
                Func<int, int> lambda = x => Local(x);
            }
        }

        public class this_;

        public class Primary(int size) // TU0003
        {
            public override string ToString() => size.ToString();
        }
        """);

    [Fact]
    public Task ExtensionMembers() => Analysis.CheckAsync("""
        [assembly: StrictUnits]

        public static class Extensions
        {
            public static int Classic(this int count) => 0; // TU0003

            extension(double value) // TU0003
            {
                [return: Plain] public double Twice() => value;
                public int Count => 0; // TU0003
            }

            extension([Metre] decimal length)
            {
                [return: Metre] public decimal Same() => length;
            }
        }
        """);

    [Fact]
    public Task OverridesAndImplementations() => Analysis.CheckAsync("""
        [assembly: StrictUnits]

        public interface IShape
        {
            double Area { get; } // TU0003
            int Sides(int extra); // TU0003
        }

        public abstract class Shape : IShape
        {
            public abstract double Area { get; }
            public int Sides(int extra) => extra;
            public virtual long Size() => 0; // TU0003
        }

        public class Circle : Shape, IComparable<Circle>
        {
            public override double Area => 0;
            public override long Size() => 1;
            public int CompareTo(Circle? other) => 0;
            public override int GetHashCode() => 0;
        }

        public class Explicit : IShape, IComparable<Explicit>
        {
            double IShape.Area => 0;
            int IShape.Sides(int extra) => extra;
            int IComparable<Explicit>.CompareTo(Explicit? other) => 0;
        }

        interface IQuiet
        {
            double Loud { get; }
            int Speak();
        }

        public class Speaker : IQuiet
        {
            public double Loud => 0; // TU0003
            public int Speak() => 0; // TU0003
        }

        class Silent : IQuiet
        {
            public double Loud => 0;
            public int Speak() => 0;
        }

        record Noted : IQuiet
        {
            double IQuiet.Loud => 0; // TU0003
            int IQuiet.Speak() => 0;
        }
        """);

    [Fact]
    public Task WhatIsNoBoundary() => Analysis.CheckAsync("""
        [assembly: StrictUnits]

        public sealed class Scaled : Unit
        {
            public int Factor;
        }

        [System.CodeDom.Compiler.GeneratedCode("tool", "1")]
        public class Made
        {
            public int Field;
        }

        public enum Level : long { Low = 1 }

        public record Empty;
        """);

    [Fact]
    public Task WithoutTheAttributeNothingIsAsked() => Analysis.CheckAsync("""
        public record Open(int Count);
        """);

    [Fact]
    public Task AKnownNumberCannotBePutWherePlainStands() => Analysis.CheckAsync("""
        class C
        {
            [Plain] double share;
            [Plain] const double Half = 0.5;

            [Metre] double length;

            static void Take([Plain] double share) { }
            static void Metres([Metre] double m) { }
            static void Swap([Plain] ref double x) { }
            [return: Plain] static double Share([Metre] double m) => m; // TU0001
            static void Many([Plain] double[] shares) { }

            void M([Metre] double m, double p, [Plain] double given, [Metre] double[] array, [Plain] List<double> list)
            {
                share = p;
                share = 1;
                share = m / m;
                share = m; // TU0001
                Take(m); // TU0001
                Take(p);
                Take(share);
                Take(m * given / m);
                share += m; // TU0001
                share *= m; // TU0001
                share *= 2;
                Metres(share); // TU0002
                length = given; // TU0002
                length = m * share;
                length = m + share; // TU0002
                length = m + Half; // TU0002
                Swap(ref m); // TU0001
                Many(array); // TU0001
                list.Add(m); // TU0001
                list[0] = m; // TU0001
                Array.Copy(array, new double[1], 1);
                System.Threading.Interlocked.Exchange(ref share, m); // TU0001
                _ = m.As<Plain>(); // TU0005
                Take(m.As<Plain>()); // Unit change: metres over one metre
                Take(given.As<Plain>());
            }
        }
        """);

    [Fact]
    public async Task TheEntryPointIsNoBoundary()
    {
        var diagnostics = await Analysis.DiagnoseProgramAsync("""
            [assembly: Freprocom.TypedUnits.StrictUnits]

            public class Program
            {
                public static int Main() => 0;
            }
            """);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task TheMessageNamesTheDeclaration()
    {
        var diagnostic = Assert.Single(await Analysis.DiagnoseAsync("""
            [assembly: StrictUnits]

            public class Limits
            {
                public decimal MaxMargin;
            }
            """));

        Assert.Equal(
            "field 'Limits.MaxMargin' is decimal without a unit. This assembly uses StrictUnits.",
            diagnostic.GetMessage(CultureInfo.InvariantCulture));
        Assert.Equal((4, 19), (diagnostic.Location.GetLineSpan().StartLinePosition.Line, diagnostic.Location.GetLineSpan().StartLinePosition.Character));
    }
}
