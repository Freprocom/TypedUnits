using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>How the classes that stand for units are read.</summary>
public sealed class UnitTests
{
    [Fact]
    public Task CyclicUnitsAreAtoms() => Analysis.CheckAsync("""
        class Loop : Per<Loop, Second>;
        class A : Per<B, Second>;
        class B : Per<A, Second>;
        class G<T> : Per<G<G<T>>, Second> where T : Unit;
        class Speed<T> : Per<T, Second> where T : Unit;

        class C
        {
            void M([Loop] double loop, [A] double a, [B] double b, [G<Metre>] double g, [Speed<Speed<Metre>>] double twice,
                [Per<Metre, Times<Second, Second>>] double expanded, [Metre] double m)
            {
                loop = loop + loop;
                a = a + 1;
                g = g * 1;
                twice = expanded;
                loop = m; // TU0001
                a = b; // TU0001
                g = m; // TU0001
            }
        }
        """);
}
