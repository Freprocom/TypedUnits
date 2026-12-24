using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TypedUnits.Analyzer;

/// <summary>
/// In an assembly that uses StrictUnits, a number at a boundary has a unit: in a field or property of a record, and
/// everywhere that is visible outside the assembly.
/// </summary>
internal sealed class StrictRules
{
    private readonly UnitSymbols _symbols;
    private readonly DeclaredUnits _declared;
    private readonly IMethodSymbol? _entryPoint;

    private StrictRules(UnitSymbols symbols, DeclaredUnits declared, IMethodSymbol? entryPoint)
    {
        _symbols = symbols;
        _declared = declared;
        _entryPoint = entryPoint;
    }

    public static void Register(CompilationStartAnalysisContext start, UnitSymbols symbols, DeclaredUnits declared)
    {
        var strict = start.Compilation.Assembly.GetAttributes()
            .Any(attribute => SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, symbols.StrictUnits));
        if (!strict)
        {
            return;
        }

        var rules = new StrictRules(symbols, declared, start.Compilation.GetEntryPoint(start.CancellationToken));
        start.RegisterSymbolAction(rules.Field, SymbolKind.Field);
        start.RegisterSymbolAction(rules.Property, SymbolKind.Property);
        start.RegisterSymbolAction(rules.Method, SymbolKind.Method);
        start.RegisterSymbolAction(rules.Type, SymbolKind.NamedType);
    }

    /// <summary>Whether code of another assembly can see a member.</summary>
    private static bool IsVisible(ISymbol symbol)
    {
        for (var current = symbol; current is not null and not INamespaceSymbol; current = current.ContainingSymbol)
        {
            if (current.DeclaredAccessibility is not (Accessibility.Public or Accessibility.Protected or Accessibility.ProtectedOrInternal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether a member asks for units where it is declared, as far as its accessibility goes.</summary>
    private static bool IsBoundary(ISymbol member) =>
        (member is IFieldSymbol or IPropertySymbol && member.ContainingType.IsRecord) || IsVisible(member);

    /// <summary>
    /// Whether an override or implementation is left to its original: one that is a boundary and is reported there, or
    /// one of another assembly, whose declaration can't be changed here.
    /// </summary>
    private static bool IsLeftToOriginal(ISymbol member)
    {
        var originals = new List<ISymbol>();
        var current = member;
        originals.AddRange(DeclarationBases.Implemented(current));
        while (DeclarationBases.Overridden(current) is { } overridden)
        {
            current = overridden;
            originals.AddRange(DeclarationBases.Implemented(current));
        }

        if (!SymbolEqualityComparer.Default.Equals(current, member))
        {
            originals.Add(current);
        }

        return originals.Any(original =>
            !SymbolEqualityComparer.Default.Equals(original.ContainingAssembly, member.ContainingAssembly) || IsBoundary(original));
    }

    private bool IsExempt(ISymbol member) =>
        member.IsImplicitlyDeclared
        || member.ContainingType is { TypeKind: TypeKind.Enum }
        || _symbols.IsUnit(member.ContainingType);

    private void Field(SymbolAnalysisContext context)
    {
        var field = (IFieldSymbol)context.Symbol;
        if (!IsExempt(field) && IsBoundary(field) && _declared.Of(field) is null)
        {
            Require(context, field.Type, field, "field '" + Qualified(field) + "'");
        }
    }

    private void Property(SymbolAnalysisContext context)
    {
        var property = (IPropertySymbol)context.Symbol;
        if (IsExempt(property) || !IsBoundary(property) || IsLeftToOriginal(property))
        {
            return;
        }

        Require(context, property.Parameters);

        // The property of a record's positional parameter is reported on the parameter.
        var positional = property.DeclaringSyntaxReferences.Any(
            declaration => declaration.GetSyntax(context.CancellationToken) is ParameterSyntax);
        if (!positional && _declared.Of(property) is null)
        {
            Require(context, property.Type, property, "property '" + Qualified(property) + "'");
        }
    }

    private void Method(SymbolAnalysisContext context)
    {
        var method = (IMethodSymbol)context.Symbol;
        if (method.MethodKind is not (MethodKind.Ordinary or MethodKind.Constructor or MethodKind.UserDefinedOperator
                or MethodKind.Conversion or MethodKind.ExplicitInterfaceImplementation)
            || IsExempt(method)
            || SymbolEqualityComparer.Default.Equals(method, _entryPoint))
        {
            return;
        }

        if (method.MethodKind == MethodKind.Constructor && method.DeclaringSyntaxReferences.Any(
                declaration => declaration.GetSyntax(context.CancellationToken) is RecordDeclarationSyntax))
        {
            Positional(context, method);
        }
        else if (IsVisible(method) && !IsLeftToOriginal(method))
        {
            Signature(context, method, method);
        }
    }

    /// <summary>
    /// The parameters of a record's primary constructor, each once for itself and the property it declares.
    /// </summary>
    private void Positional(SymbolAnalysisContext context, IMethodSymbol constructor)
    {
        var visible = IsVisible(constructor);
        foreach (var parameter in constructor.Parameters)
        {
            var property = constructor.ContainingType.GetMembers(parameter.Name)
                .OfType<IPropertySymbol>()
                .FirstOrDefault(declared => declared.Locations.SequenceEqual(parameter.Locations));
            ISymbol? boundary = visible ? parameter : property;
            if (boundary is not null && _declared.Of(boundary) is null)
            {
                Require(context, parameter.Type, parameter, "parameter '" + parameter.Name + "'");
            }
        }
    }

    /// <summary>A delegate's signature, or the receiver that an extension block declares for its members.</summary>
    private void Type(SymbolAnalysisContext context)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.ExtensionParameter is { } receiver && IsVisible(type.ContainingType) && _declared.Of(receiver) is null)
        {
            Require(context, receiver.Type, receiver, "parameter '" + receiver.Name + "'");
        }

        if (type.DelegateInvokeMethod is { } invoke && IsVisible(type) && !IsExempt(type))
        {
            Signature(context, invoke, type);
        }
    }

    /// <summary>The parameters and the return value of a method, or of a delegate by its method.</summary>
    private void Signature(SymbolAnalysisContext context, IMethodSymbol method, ISymbol named)
    {
        Require(context, method.Parameters);
        if (_declared.OfReturn(method) is null)
        {
            Require(context, method.ReturnType, named, "return value of '" + named.Name + "'");
        }
    }

    private void Require(SymbolAnalysisContext context, IEnumerable<IParameterSymbol> parameters)
    {
        foreach (var parameter in parameters.Where(parameter => _declared.Of(parameter) is null))
        {
            Require(context, parameter.Type, parameter, "parameter '" + parameter.Name + "'");
        }
    }

    private static void Require(SymbolAnalysisContext context, ITypeSymbol type, ISymbol at, string description)
    {
        if (Numbers.Holds(type))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Diagnostics.UndeclaredBoundary,
                at.Locations[0],
                description,
                type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
        }
    }

    private static string Qualified(ISymbol member) => member.ContainingType.Name + "." + member.Name;
}
