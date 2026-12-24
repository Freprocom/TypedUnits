using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace TypedUnits.Analyzer;

/// <summary>What the rules share while they evaluate one member.</summary>
internal sealed class MemberState(
    UnitSymbols symbols,
    DeclaredUnits declared,
    Dictionary<IOperation, UnitValue> values,
    LocalUnits locals,
    UnitChecks checks,
    ISymbol owner)
{
    public UnitSymbols Symbols { get; } = symbols;

    public DeclaredUnits Declared { get; } = declared;

    public LocalUnits Locals { get; } = locals;

    public UnitChecks Checks { get; } = checks;

    public ISymbol Owner { get; } = owner;

    /// <summary>The value of an operation that was evaluated before the current one. An absent operation is a constant.</summary>
    public UnitValue ValueOf(IOperation? operation) =>
        operation is null ? UnitValue.Constant
        : values.TryGetValue(operation, out var value) ? value
        : UnitValue.Plain;

    public Operand OperandOf(IOperation operation, string? name = null) => new(ValueOf(operation), operation, name);
}
