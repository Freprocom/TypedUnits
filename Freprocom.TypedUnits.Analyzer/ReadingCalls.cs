using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Freprocom.TypedUnits.Analyzer;

/// <summary>
/// The calls of the .NET library that read a number from text, JSON, a data reader or bytes. The number such a call
/// gives, as its result or through an out parameter, has no unit yet.
/// </summary>
internal static class ReadingCalls
{
    private static readonly string[] Widths =
        ["SByte", "Byte", "Int16", "UInt16", "Int32", "UInt32", "Int64", "UInt64", "Single", "Double", "Decimal"];

    private static readonly string[] Binary =
        ["Int16", "UInt16", "Int32", "UInt32", "Int64", "UInt64", "Int128", "UInt128", "Half", "Single", "Double"];

    private static readonly string[] OtherNumbers = ["IntPtr", "UIntPtr", "Int128", "UInt128", "Half"];

    private static readonly string[] Orders = ["LittleEndian", "BigEndian"];

    private static readonly string[] Getters = ["Get", "TryGet"];

    private static readonly string[] Columns = ["Byte", "Int16", "Int32", "Int64", "Float", "Double", "Decimal"];

    private static readonly string[] Typed = ["GetFieldValue", "GetFieldValueAsync"];

    private static readonly string[] Readers = ["Read", "TryRead"];

    /// <summary>By containing type, the methods that read a number.</summary>
    private static readonly ImmutableDictionary<string, ImmutableHashSet<string>> Table = BuildTable();

    /// <summary>The names in the table, so that a method of another name is passed by at once.</summary>
    private static readonly ImmutableHashSet<string> Names = Table.Values.SelectMany(methods => methods)
        .ToImmutableHashSet(StringComparer.Ordinal);

    private static ImmutableDictionary<string, ImmutableHashSet<string>> BuildTable()
    {
        var table = ImmutableDictionary.CreateBuilder<string, ImmutableHashSet<string>>(StringComparer.Ordinal);
        foreach (var number in Widths.Concat(OtherNumbers))
        {
            Add("System." + number, ["Parse", "TryParse"]);
        }

        Add("System.Numerics.BigInteger", ["Parse", "TryParse"]);
        Add("System.Runtime.InteropServices.NFloat", ["Parse", "TryParse"]);

        // Only from a string or an object: from another number it is a conversion.
        Add("System.Convert", Widths.Select(number => "To" + number));

        var json = Widths.SelectMany(number => Getters.Select(getter => getter + number)).ToArray();
        Add("System.Text.Json.JsonElement", json);
        Add("System.Text.Json.Utf8JsonReader", json);
        Add("System.Text.Json.Nodes.JsonNode", ["GetValue", "op_Explicit"]);
        Add("System.Text.Json.Nodes.JsonValue", ["TryGetValue"]);
        Add("System.Text.Json.JsonSerializer", ["Deserialize", "DeserializeAsync"]);

        var record = Columns.Select(number => "Get" + number).ToArray();
        Add("System.Data.IDataRecord", record);
        Add("System.Data.Common.DbDataReader", record.Concat(Typed));

        Add("System.IO.BinaryReader", Widths.Append("Half").Select(number => "Read" + number));
        Add(
            "System.Buffers.Binary.BinaryPrimitives",
            Binary.Append("IntPtr").Append("UIntPtr").SelectMany(number => Orders
                .SelectMany(order => Readers.Select(reader => reader + number + order))));
        Add("System.BitConverter", Binary.Select(number => "To" + number));
        return table.ToImmutable();

        void Add(string type, System.Collections.Generic.IEnumerable<string> methods) =>
            table.Add(type, methods.ToImmutableHashSet(StringComparer.Ordinal));
    }

    /// <summary>Whether what the method returns is a number it has read, alone, or as a nullable or a task of one.</summary>
    public static bool Returns(IMethodSymbol method) => IsReading(method) && IsNumber(method.ReturnType);

    /// <summary>Whether the method gives a number it has read through this parameter.</summary>
    public static bool Writes(IMethodSymbol method, IParameterSymbol parameter) =>
        parameter.RefKind == RefKind.Out && IsNumber(parameter.Type) && IsReading(method);

    private static bool IsNumber(ITypeSymbol type)
    {
        while (type is INamedTypeSymbol { IsGenericType: true, Name: "Nullable" or "Task" or "ValueTask" } wrapper)
        {
            type = wrapper.TypeArguments[0];
        }

        return Numbers.IsNumber(type);
    }

    /// <summary>A data reader of a provider overrides the methods of <c>DbDataReader</c>.</summary>
    private static bool IsReading(IMethodSymbol method)
    {
        // What a method overrides has its name.
        if (!Names.Contains(method.Name))
        {
            return false;
        }

        for (var current = method; current is not null; current = current.OverriddenMethod)
        {
            if (Table.TryGetValue(NameOf(current.ContainingType), out var methods) && methods.Contains(current.Name)
                && (current.ContainingType.Name != "Convert"
                    || current.Parameters[0].Type.SpecialType is SpecialType.System_String or SpecialType.System_Object))
            {
                return true;
            }
        }

        return false;
    }

    private static string NameOf(INamedTypeSymbol type) => type.ContainingNamespace.ToDisplayString() + "." + type.Name;
}
