using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary><c>As</c> for numbers, nullable ones and <c>BigInteger</c> included.</summary>
public sealed class ExtensionTests
{
    private sealed class Gram : Unit;

    [Theory]
    [InlineData("sbyte")]
    [InlineData("byte")]
    [InlineData("short")]
    [InlineData("ushort")]
    [InlineData("int")]
    [InlineData("uint")]
    [InlineData("long")]
    [InlineData("ulong")]
    [InlineData("float")]
    [InlineData("double")]
    [InlineData("decimal")]
    [InlineData("System.Numerics.BigInteger")]
    public Task GivesAUnit(string type) => Analysis.CheckAsync($$"""
        [InRange(0, 100)] sealed class Percent : Unit;

        class C
        {
            static void Take([Metre] {{type}} metres) { }
            static void TakeMaybe([Metre] {{type}}? metres) { }
            static void Time([Second] {{type}} seconds) { }

            void M({{type}} plain, {{type}}? maybe, [Second] {{type}} seconds, [Second] {{type}}? later)
            {
                Take(plain.As<Metre>());
                TakeMaybe(maybe.As<Metre>());
                Time(plain.As<Metre>()); // TU0001
                TakeMaybe(later.As<Second>()); // TU0001
                TakeMaybe(later.As<Metre>()); // TU0005
                Take(seconds.As<Metre>()); // TU0005
                TakeMaybe(later.As<Metre>()); // Unit change: the clock runs at one metre a second
                // Unit change: this changes nothing // TU0004
                _ = maybe.As<Metre>();
                TakeMaybe(maybe);  // TU0002
                TakeMaybe(plain.As<Metre>());
                var kept = maybe.As<Metre>();
                TakeMaybe(kept);
                Take(maybe?.As<Metre>() ?? default);
            }
        }
        """);

    [Fact]
    public Task HoldsTheRangeAndExactUnits() => Analysis.CheckAsync("""
        [InRange(0, 100)] sealed class Percent : Unit;
        [Exact] sealed class Usd : Unit;

        class C
        {
            [Percent] int? kept;

            void M(double? floating, decimal? money, System.Numerics.BigInteger? big)
            {
                kept = 100;
                kept = 101; // TU0006
                _ = ((int?)50).As<Percent>();
                _ = ((int?)null).As<Percent>();
                _ = ((int?)101).As<Percent>(); // TU0006
                _ = ((decimal?)-1).As<Percent>(); // TU0006
                _ = ((System.Numerics.BigInteger)101).As<Percent>();
                _ = floating.As<Usd>(); // TU0008
                _ = money.As<Usd>();
                _ = big.As<Usd>();
            }
        }
        """);

    [Fact]
    public void ReturnsTheNumberUnchanged()
    {
        decimal? money = 1.5m;
        decimal? none = null;
        BigInteger big = BigInteger.Pow(10, 30);
        BigInteger? maybe = big;

        Assert.Equal(1.5m, money.As<Gram>());
        Assert.Null(none.As<Gram>());
        Assert.Equal(big, big.As<Gram>());
        Assert.Equal(big, maybe.As<Gram>());
    }

    [Fact]
    public void EveryNumberAndItsNullableHaveItInlined()
    {
        var methods = typeof(UnitExtensions).GetMethods(BindingFlags.Public | BindingFlags.Static);
        var types = methods.Select(method => method.GetParameters()[0].ParameterType).ToHashSet();

        Assert.All(types.Where(type => Nullable.GetUnderlyingType(type) is null), type => Assert.Contains(typeof(Nullable<>).MakeGenericType(type), types));
        Assert.Equal(24, types.Count);
        Assert.All(methods, method => Assert.Equal(
            MethodImplAttributes.AggressiveInlining, method.MethodImplementationFlags & MethodImplAttributes.AggressiveInlining));
    }
}
