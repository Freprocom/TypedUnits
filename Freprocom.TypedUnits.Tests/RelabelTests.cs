using System.Globalization;
using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>Changing the unit of a number with <c>As</c> needs a written reason.</summary>
public sealed class RelabelTests
{
    [Fact]
    public Task AChangeNeedsAReason() => Analysis.CheckAsync("""
        class C
        {
            static void Take([Count<Trade>] int hits) { }

            void M([Count<Row>] int rows, [Count<Trade>] int trades, int plain)
            {
                Take(rows.As<Count<Trade>>()); // TU0005
                Take(rows.As<Count<Trade>>()); // Unit change: each row is one trade
                // Unit change: each row is one trade
                Take(rows.As<Count<Trade>>());
                Take(rows // Unit change: each row is one trade
                    .As<Count<Trade>>());
                // Unit change: the line the call starts on is below this one
                Take((rows + rows)
                    .As<Count<Trade>>());
                Take(trades.As<Count<Trade>>());
                Take(plain.As<Count<Trade>>());
                var both = rows.As<Count<Trade>>() + rows.As<Count<Trade>>(); // Unit change: two at once
            }
        }
        """);

    [Fact]
    public Task WhatIsNoReason() => Analysis.CheckAsync("""
        class C
        {
            void M([Count<Row>] int rows)
            {
                // Unit change:
                _ = rows.As<Count<Trade>>(); // TU0005
                // Unit change: 42 !
                _ = rows.As<Count<Trade>>(); // TU0005
                // Unit change: too far above // TU0004

                _ = rows.As<Count<Trade>>(); // TU0005
                _ = 1; // Unit change: at the end of the line above // TU0004
                _ = rows.As<Count<Trade>>(); // TU0005
                /* Unit change: not this kind of comment */
                _ = rows.As<Count<Trade>>(); // TU0005
            }
        }
        """);

    [Fact]
    public Task ACommentThatExplainsNothingIsReported() => Analysis.CheckAsync("""
        class C
        {
            // Unit change: above a field // TU0004
            [Metre] double kept;

            void M([Metre] double m, [Second] double s, [Count<Row>] int rows, int plain)
            {
                _ = m.As<Metre>(); // Unit change: the same unit // TU0004
                _ = plain.As<Metre>(); // Unit change: no unit before // TU0004
                // Unit change: no call here // TU0004
                kept = m;
                /* a */ // Unit change: alone enough, though no call follows // TU0004
            }
        }
        // Unit change: after everything // TU0004
        """);

    [Fact]
    public Task TheCommentHidesNoOtherMix() => Analysis.CheckAsync("""
        class C
        {
            static void Take([Metre] double m, [Second] double s) { }

            void M([Metre] double m, [Second] double s, double p)
            {
                // Unit change: for the first argument only
                Take(s.As<Metre>(), m); // TU0001
                // Unit change: nothing to change // TU0004
                Take(p, s); // TU0002
            }
        }
        """);

    [Fact]
    public async Task TheMessagesSayWhatToDo()
    {
        var diagnostics = await Analysis.DiagnoseAsync("""
            class C
            {
                // Unit change: nothing

                void M([Count<Row>] int x) => x.As<Count<Trade>>();
            }
            """);

        Assert.Equal(
            [
                "This comment explains no change of unit. Remove it.",
            ],
            diagnostics.Where(diagnostic => diagnostic.Id == "TU0004").Select(diagnostic => diagnostic.GetMessage(CultureInfo.InvariantCulture)));
    }

    [Fact]
    public async Task AMissingReasonNamesTheDeclaration()
    {
        var diagnostic = Assert.Single(await Analysis.DiagnoseAsync("""
            class C
            {
                int M([Count<Row>] int x) => x.As<Count<Trade>>();
            }
            """));

        Assert.Equal("TU0005", diagnostic.Id);
        Assert.Equal(
            "As changes 'x' from Count<Row> (parameter 'x', Test.cs:3) to Count<Trade> without a written reason in a comment '// Unit change: <reason>'",
            diagnostic.GetMessage(CultureInfo.InvariantCulture));
    }
}
