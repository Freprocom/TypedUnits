using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using TypedUnits.Analyzer;
using Xunit;

namespace TypedUnits.Tests;

/// <summary>Compiles source in memory and runs the units analyzer on it.</summary>
internal static partial class Analysis
{
    /// <summary>What every test source may use without saying so.</summary>
    private const string Prelude = """
        global using System;
        global using System.Collections.Generic;
        global using System.Linq;
        global using System.Threading.Tasks;
        global using TypedUnits;

        sealed class Metre : Unit;
        sealed class Second : Unit;
        sealed class Kilometre : Unit;
        sealed class Row : Unit;
        sealed class Trade : Unit;
        sealed class Count<T> : Unit;
        sealed class MetresPerSecond : Per<Metre, Second>;
        """;

    private static readonly ImmutableArray<MetadataReference> References =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Append(typeof(Unit).Assembly.Location)
            .Distinct()
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToImmutableArray();

    /// <summary>
    /// Requires exactly the diagnostics that the <c>// TU0001</c> comments at the ends of the source's lines name.
    /// </summary>
    public static Task CheckAsync(string source, params MetadataReference[] libraries) =>
        CheckAsync([("Prelude.cs", Prelude), ("Test.cs", source)], libraries);

    /// <summary>The same for a whole program, which declares everything it uses itself.</summary>
    public static Task CheckProgramAsync(string source) => CheckAsync([("Program.cs", source)], []);

    public static Task<ImmutableArray<Diagnostic>> DiagnoseAsync(string source) =>
        DiagnoseAsync([("Prelude.cs", Prelude), ("Test.cs", source)], []);

    private static async Task CheckAsync((string Path, string Source)[] files, MetadataReference[] libraries)
    {
        var source = files[^1].Source;
        var expected = source.Split('\n')
            .Select((text, index) => (Line: index + 1, Id: ExpectedId().Match(text)))
            .Where(line => line.Id.Success)
            .Select(line => $"line {line.Line}: {line.Id.Groups[1].Value}");
        var actual = (await DiagnoseAsync(files, libraries))
            .Select(diagnostic => $"line {diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1}: {diagnostic.Id}");

        Assert.Equal(expected.Order().Distinct(), actual.Order().Distinct());
    }

    private static async Task<ImmutableArray<Diagnostic>> DiagnoseAsync((string Path, string Source)[] files, MetadataReference[] libraries)
    {
        var compilation = Compile("Tested", libraries, files);
        var analyzed = compilation.WithAnalyzers([new UnitsAnalyzer()]);
        return await analyzed.GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>How many passes over the members of the source the analyzer needed, and how long it ran.</summary>
    public static async Task<(int Passes, TimeSpan Time)> MeasureAsync(string source)
    {
        var analyzer = new UnitsAnalyzer();
        var compilation = Compile("Tested", [], ("Prelude.cs", Prelude), ("Test.cs", source));
        var clock = Stopwatch.StartNew();
        await compilation.WithAnalyzers([analyzer]).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        return (analyzer.Passes, clock.Elapsed);
    }

    /// <summary>Builds a second assembly and returns a reference to its image.</summary>
    public static MetadataReference Library(string name, string source)
    {
        using var image = new MemoryStream();
        var result = Compile(name, [], ("Library.cs", source)).Emit(image, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
        return MetadataReference.CreateFromImage(image.ToArray());
    }

    private static CSharpCompilation Compile(string name, MetadataReference[] libraries, params (string Path, string Source)[] files)
    {
        var compilation = CSharpCompilation.Create(
            name,
            files.Select(file => CSharpSyntaxTree.ParseText(file.Source, path: file.Path, cancellationToken: TestContext.Current.CancellationToken)),
            References.AddRange(libraries),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        var errors = compilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        Assert.Empty(errors);
        return compilation;
    }

    [GeneratedRegex(@"// (TU\d{4})\s*$")]
    private static partial Regex ExpectedId();
}
