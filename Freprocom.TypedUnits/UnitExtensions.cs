using System.Numerics;
using System.Runtime.CompilerServices;

namespace Freprocom.TypedUnits;

/// <summary>Gives a unit to a number that has none. The number itself is returned unchanged.</summary>
public static class UnitExtensions
{
    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static sbyte As<TUnit>(this sbyte value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static sbyte? As<TUnit>(this sbyte? value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte As<TUnit>(this byte value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte? As<TUnit>(this byte? value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static short As<TUnit>(this short value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static short? As<TUnit>(this short? value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ushort As<TUnit>(this ushort value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ushort? As<TUnit>(this ushort? value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int As<TUnit>(this int value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int? As<TUnit>(this int? value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint As<TUnit>(this uint value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint? As<TUnit>(this uint? value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long As<TUnit>(this long value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long? As<TUnit>(this long? value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong As<TUnit>(this ulong value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ulong? As<TUnit>(this ulong? value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float As<TUnit>(this float value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float? As<TUnit>(this float? value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double As<TUnit>(this double value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? As<TUnit>(this double? value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static decimal As<TUnit>(this decimal value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static decimal? As<TUnit>(this decimal? value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static BigInteger As<TUnit>(this BigInteger value)
        where TUnit : Unit => value;

    /// <summary>Reads the value as a number of <typeparamref name="TUnit"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static BigInteger? As<TUnit>(this BigInteger? value)
        where TUnit : Unit => value;
}
