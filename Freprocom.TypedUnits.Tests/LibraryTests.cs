using System.Globalization;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>Members of the base library that keep, combine or compare units.</summary>
public sealed class LibraryTests
{
    [Fact]
    public Task RefAndOutOfATypeParameterAreItsSources() => Analysis.CheckAsync("""
        class C
        {
            [Metre] double[] kept = [];

            static void Swap<T>(ref T a, ref T b) => (a, b) = (b, a);
            static void Copy<T>(T from, out T to) => to = from;
            static void Take([Metre] double x) { }

            void M([Metre] double m, [Second] double s, [Metre] double[] array, int n)
            {
                Array.Resize(ref kept, n);
                var local = array;
                Array.Resize(ref local, n);
                Take(local[0]);
                Copy(m, out var copied);
                Take(copied);
                double one = m, two = 0;
                Swap(ref one, ref two);
                Take(two);
                Swap(ref m, ref s); // TU0001
                Copy(s, out kept[0]); // TU0001
            }
        }
        """);

    [Fact]
    public Task MembersThatContainTheTypeArgument() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] Dictionary<int, double> byId, [Metre] List<double> list, [Metre] double m, [Second] double s)
            {
                m = byId.Values.Sum() + byId.Values.First() + list.ToArray()[0] + list.GetRange(0, 1)[0];
                s = byId.Values.Sum(); // TU0001
                foreach (var value in byId.Values)
                {
                    s = value; // TU0001
                }

                m = byId.Keys.First(); // TU0002
            }
        }
        """);

    [Fact]
    public Task DeconstructedPairs() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] Dictionary<int, double> byId, [Metre] double m, [Second] double s)
            {
                foreach (var (key, value) in byId)
                {
                    m = value;
                    s = value; // TU0001
                    m = key; // TU0002
                }

                var (first, second) = byId.First();
                m = second;
                s = second; // TU0001
                m = first; // TU0002
            }
        }
        """);

    [Fact]
    public Task EqualsAndCompareTo() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] double m, [Second] double s, [Metre] int n, double p)
            {
                _ = m.CompareTo(m) + n.CompareTo(1);
                _ = m.Equals(2.0);
                _ = m.CompareTo(s); // TU0001
                _ = m.Equals(s); // TU0001
                _ = n.CompareTo((int)p); // TU0002
                _ = m.Equals((object)s);
            }
        }
        """);

    [Fact]
    public Task MoreMath() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] double m, [Second] double s, [Times<Metre, Times<Metre, Metre>>] double volume, double p)
            {
                m = double.Hypot(m, m) + double.MaxMagnitude(m, 1) + double.MinMagnitude(m, m);
                m = Math.CopySign(m, s) + Math.BitIncrement(m) + Math.BitDecrement(m) + MathF.CopySign((float)m, -1f);
                m = Math.Cbrt(volume) + double.Cbrt(m * m * m);
                s = Math.Cbrt(volume); // TU0001
                _ = double.Hypot(m, s); // TU0001
                _ = Math.MaxMagnitude(m, p); // TU0002
                _ = Math.Atan2(m, m) + p;
                _ = Math.Atan2(m, s); // TU0001
            }
        }
        """);

    [Fact]
    public Task MethodGroupsAsSelectors() => Analysis.CheckAsync("""
        class C
        {
            [return: Second] static double Duration([Metre] double length) => 1;
            static double Unknown(double x) => x;

            void M([Metre] double[] l, [Times<Metre, Metre>] double[] areas, [Metre] List<double> list, [Metre] double m, [Second] double s)
            {
                m = l.Select(Math.Abs).First() + l.Sum(Math.Abs) + areas.Select(Math.Sqrt).First() + list.ConvertAll(Math.Abs)[0];
                m = l.Aggregate(Math.Max);
                s = l.Select(Math.Abs).First(); // TU0001
                s = l.Select(Duration).First();
                m = l.Select(Unknown).First(); // TU0002
            }
        }
        """);

    [Fact]
    public async Task TheLibraryInTwoReferencesIsReported()
    {
        const string library = "namespace Freprocom.TypedUnits; public abstract class Unit;";

        var diagnostic = Assert.Single(await Analysis.DiagnoseWithoutLibraryAsync(
            "class C;", Analysis.Library("LibraryB", library), Analysis.Library("LibraryA", library)));

        Assert.Equal("TU0009", diagnostic.Id);
        Assert.Equal(Location.None, diagnostic.Location);
        Assert.Equal(
            "Freprocom.TypedUnits.Unit is in more than one reference (LibraryA, LibraryB), so no unit is checked. Keep one of them.",
            diagnostic.GetMessage(CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task WithoutTheLibraryNothingIsSaid() =>
        Assert.Empty(await Analysis.DiagnoseWithoutLibraryAsync("class C;"));

    [Fact]
    public Task TheOtherTypesAreTakenFromWhereUnitIs() => Analysis.CheckAsync(
        """
        class C
        {
            void M([Second] double s, [Metre] double m)
            {
                m = s.As<Metre>(); // TU0005
            }
        }
        """,
        Analysis.Library("Other", "namespace Freprocom.TypedUnits; public static class UnitExtensions;"));
}
