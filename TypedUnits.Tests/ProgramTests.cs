using Xunit;

namespace TypedUnits.Tests;

/// <summary>The acceptance pair: one program with four mixed units, and the same program put right.</summary>
public sealed class ProgramTests
{
    [Theory]
    [InlineData("Mixed.cs")]
    [InlineData("Fixed.cs")]
    public async Task Program(string file)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Programs", file);
        await Analysis.CheckProgramAsync(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
    }
}
