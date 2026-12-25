using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection;
using System.Text.RegularExpressions;
using Freprocom.TypedUnits.Analyzer;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>Compiles source in memory and runs the units analyzer on it.</summary>
internal static partial class Analysis
{
    /// <summary>What every test source may use without saying so.</summary>
    private const string Prelude = """
        global using System;
        global using System.Collections.Generic;
        global using System.Linq;
        global using System.Threading.Tasks;
        global using Freprocom.TypedUnits;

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

    public static Task<ImmutableArray<Diagnostic>> DiagnoseAsync(string source, params MetadataReference[] libraries) =>
        DiagnoseAsync([("Prelude.cs", Prelude), ("Test.cs", source)], libraries);

    private static async Task CheckAsync((string Path, string Source)[] files, MetadataReference[] libraries)
    {
        var source = files[^1].Source;
        var expected = source.Split('\n')
            .Select((text, index) => (Line: index + 1, Id: ExpectedId().Match(text)))
            .Where(line => line.Id.Success)
            .Select(line => $"line {line.Line}: {line.Id.Groups[1].Value}");
        var all = await DiagnoseAsync(files, libraries);

        // One mistake gives one error.
        Assert.Empty(all.GroupBy(diagnostic => diagnostic.ToString()).Where(same => same.Count() > 1).Select(same => same.Key));
        var actual = all
            .Select(diagnostic => $"line {diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1}: {diagnostic.Id}");

        Assert.Equal(expected.Order().Distinct(), actual.Order().Distinct());
    }

    private static async Task<ImmutableArray<Diagnostic>> DiagnoseAsync(
        (string Path, string Source)[] files,
        MetadataReference[] libraries,
        OutputKind kind = OutputKind.DynamicallyLinkedLibrary)
    {
        var compilation = Compile("Tested", libraries, kind, files);
        var analyzed = compilation.WithAnalyzers([new UnitsAnalyzer()]);
        return await analyzed.GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>What the analyzer says about a program that is built to be run.</summary>
    public static Task<ImmutableArray<Diagnostic>> DiagnoseProgramAsync(string source) =>
        DiagnoseAsync([("Program.cs", source)], [], OutputKind.ConsoleApplication);

    /// <summary>Builds a program, runs it and returns what it writes.</summary>
    public static string Run(string source)
    {
        using var image = new MemoryStream();
        var compilation = Compile("Run", [], OutputKind.ConsoleApplication, ("Program.cs", source));
        var result = compilation.Emit(image, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));

        using var written = new StringWriter();
        var before = Console.Out;
        Console.SetOut(written);
        try
        {
            Assembly.Load(image.ToArray()).EntryPoint?.Invoke(null, null);
        }
        finally
        {
            Console.SetOut(before);
        }

        return written.ToString();
    }

    /// <summary>What the analyzer says about a source that sees the library only in the given references.</summary>
    public static Task<ImmutableArray<Diagnostic>> DiagnoseWithoutLibraryAsync(string source, params MetadataReference[] libraries)
    {
        var path = typeof(Unit).Assembly.Location;
        var others = References.Where(reference => reference.Display != path).Concat(libraries);
        var compilation = CSharpCompilation.Create(
            "Tested",
            [CSharpSyntaxTree.ParseText(source, path: "Test.cs", cancellationToken: TestContext.Current.CancellationToken)],
            others,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.Empty(compilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        return compilation.WithAnalyzers([new UnitsAnalyzer()]).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>How many passes over the members of the source the analyzer needed, and how long it ran.</summary>
    public static async Task<(int Passes, TimeSpan Time)> MeasureAsync(string source)
    {
        var analyzer = new UnitsAnalyzer();
        var compilation = Compile("Tested", [], OutputKind.DynamicallyLinkedLibrary, ("Prelude.cs", Prelude), ("Test.cs", source));
        var clock = Stopwatch.StartNew();
        await compilation.WithAnalyzers([analyzer]).GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);
        return (analyzer.Passes, clock.Elapsed);
    }

    /// <summary>Builds a second assembly and returns a reference to its image.</summary>
    public static MetadataReference Library(string name, string source)
    {
        using var image = new MemoryStream();
        var result = Compile(name, [], OutputKind.DynamicallyLinkedLibrary, ("Library.cs", source)).Emit(image, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
        return MetadataReference.CreateFromImage(image.ToArray());
    }

    private static CSharpCompilation Compile(
        string name,
        MetadataReference[] libraries,
        OutputKind kind,
        params (string Path, string Source)[] files)
    {
        var compilation = CSharpCompilation.Create(
            name,
            files.Select(file => CSharpSyntaxTree.ParseText(file.Source, path: file.Path, cancellationToken: TestContext.Current.CancellationToken)),
            References.AddRange(libraries),
            new CSharpCompilationOptions(kind, nullableContextOptions: NullableContextOptions.Enable));
        var errors = compilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        Assert.Empty(errors);
        return compilation;
    }

    [GeneratedRegex(@"// (TU\d{4})\s*$")]
    private static partial Regex ExpectedId();
}
