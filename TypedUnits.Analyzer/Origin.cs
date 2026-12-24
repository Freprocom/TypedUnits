using System;
using System.IO;
using Microsoft.CodeAnalysis;

namespace TypedUnits.Analyzer;

/// <summary>What declared a unit, and where.</summary>
internal sealed class Origin : IEquatable<Origin>
{
    private readonly string _description;
    private readonly string _place;

    private Origin(string description, string place, Location? location)
    {
        _description = description;
        _place = place;
        Location = location;
    }

    /// <summary>Absent for a declaration in another assembly: a diagnostic can't point there.</summary>
    public Location? Location { get; }

    public static Origin InSource(string description, Location location)
    {
        var span = location.GetLineSpan();
        return new Origin(description, Path.GetFileName(span.Path) + ":" + (span.StartLinePosition.Line + 1), location);
    }

    public static Origin InAssembly(string description, IAssemblySymbol assembly) => new(description, assembly.Name, null);

    public bool Equals(Origin? other) =>
        other is not null && _description == other._description && _place == other._place && Equals(Location, other.Location);

    public override bool Equals(object? obj) => Equals(obj as Origin);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(_description);

    public override string ToString() => _description + ", " + _place;
}
