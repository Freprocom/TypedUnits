using System;
using System.IO;
using Microsoft.CodeAnalysis;

namespace Freprocom.TypedUnits.Analyzer;

/// <summary>What declared a unit, and where.</summary>
internal sealed class Origin : IEquatable<Origin>
{
    private Origin(string description, string place, Location? location)
    {
        Description = description;
        Place = place;
        Location = location;
    }

    public string Description { get; }

    public string Place { get; }

    /// <summary>Absent for a declaration in another assembly: a diagnostic can't point there.</summary>
    public Location? Location { get; }

    public static Origin InSource(string description, Location location)
    {
        var span = location.GetLineSpan();
        return new Origin(description, Path.GetFileName(span.Path) + ":" + (span.StartLinePosition.Line + 1), location);
    }

    public static Origin InAssembly(string description, IAssemblySymbol assembly) => new(description, assembly.Name, null);

    /// <summary>The same place under another description.</summary>
    public Origin Named(string description) => new(description, Place, Location);

    public bool Equals(Origin? other) =>
        other is not null && Description == other.Description && Place == other.Place && Equals(Location, other.Location);

    public override bool Equals(object? obj) => Equals(obj as Origin);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Description);

    public override string ToString() => Description + ", " + Place;
}
