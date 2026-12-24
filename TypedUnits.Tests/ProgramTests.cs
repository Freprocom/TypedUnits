using Xunit;

namespace TypedUnits.Tests;

/// <summary>
/// The acceptance programs: one with four mixed units, the same program put right, and one that uses StrictUnits.
/// </summary>
public sealed class ProgramTests
{
    [Theory]
    [InlineData("Mixed.cs")]
    [InlineData("Fixed.cs")]
    [InlineData("Strict.cs")]
    public async Task Program(string file)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Programs", file);
        await Analysis.CheckProgramAsync(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
    }
}
