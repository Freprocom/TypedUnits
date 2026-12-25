using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>
/// The acceptance programs: one with four mixed units, the same program put right, one that uses StrictUnits, one
/// with exact units and a range and one that reads its numbers from JSON.
/// </summary>
public sealed class ProgramTests
{
    [Theory]
    [InlineData("Mixed.cs")]
    [InlineData("Fixed.cs")]
    [InlineData("Strict.cs")]
    [InlineData("Exact.cs")]
    [InlineData("Reader.cs")]
    public async Task Program(string file) => await Analysis.CheckProgramAsync(await ReadAsync(file));

    [Fact]
    public async Task TheReaderWithoutItsMixBuildsAndRuns()
    {
        var lines = (await ReadAsync("Reader.cs")).Split('\n');
        var source = string.Join('\n', lines.Where(line => !line.Contains("// TU", StringComparison.Ordinal)));

        Assert.Empty(await Analysis.DiagnoseProgramAsync(source));
        Assert.Equal("42.25", Analysis.Run(source).Trim());
    }

    private static Task<string> ReadAsync(string file) =>
        File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Programs", file), TestContext.Current.CancellationToken);
}
