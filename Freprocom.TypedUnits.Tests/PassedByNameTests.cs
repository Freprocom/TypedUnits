using System.Globalization;
using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>A function passed by name says what a call of it says.</summary>
public sealed class PassedByNameTests
{
    private const string Folding = """
        class C
        {
            static int Sum(int x, int y) => x + y;
            static T Fold<T>(T x, T y, Func<T, T, T> combine) => combine(x, y);
            static int Run(int x, int y, Func<int, int, int> combine) => combine(x, y);
            static void Take([Metre] int metres) { }

        """;

    [Fact]
    public Task TheResultHasNoUnitAsThatOfADirectCallHasNone() => Analysis.CheckAsync(Folding + """
            void M([Metre] int a, [Metre] int b)
            {
                int Local(int x, int y) => x + y;
                Func<int, int, int> stored = Sum;

                var direct = Sum(a, b);
                var named = Fold(a, b, Sum);
                var local = Fold(a, b, Local);
                var held = Fold(a, b, stored);
                var folded = new[] { a, b }.Aggregate(Sum);
                var run = Run(a, b, Sum);
                Take(direct); // TU0002
                Take(named); // TU0002
                Take(local); // TU0002
                Take(held); // TU0002
                Take(folded); // TU0002
                Take(run); // TU0002
                Take(Sum(a, b)); // TU0002
                Take(Local(a, b)); // TU0002
                Take(stored(a, b)); // TU0002
                Take(Fold(a, b, Sum)); // TU0002
            }
        }
        """);

    [Fact]
    public Task WhatDoesNotComeFromTheFunctionIsStillChecked() => Analysis.CheckAsync(Folding + """
            [return: Second] static int Time(int x, int y) => 1;
            static void Keep([Metre] Func<int, int, int> combine) { }

            void M([Metre] int a, [Metre] int b, [Second] int s)
            {
                _ = Fold(a, s, Sum); // TU0001
                _ = Fold(a, b, Time); // TU0001
                Take(Fold(a, b, Math.Max));

                // What a lambda written in place gives is seen, so it is held against the others there.
                _ = Fold(a, b, (x, y) => Sum(x, y)); // TU0002
                Keep(Sum); // TU0002
            }
        }
        """);

    [Fact]
    public async Task TheMessageNamesTheResult()
    {
        var diagnostics = await Analysis.DiagnoseAsync(Folding + """
                static void Keep([Metre] Func<int, int, int> combine) { }

                void M([Metre] int a, [Metre] int b)
                {
                    Take(Fold(a, b, Sum));
                    Keep(Sum);
                }
            }
            """);

        Assert.Equal(
            [
                "'Fold(a, b, Sum)' has no unit, but parameter 'metres' is Metre (Test.cs:6)",
                "the result of 'Sum' has no unit, but parameter 'combine' is Metre (Test.cs:7)",
            ],
            diagnostics.OrderBy(diagnostic => diagnostic.Location.SourceSpan.Start)
                .Select(diagnostic => diagnostic.GetMessage(CultureInfo.InvariantCulture)));
    }
}
