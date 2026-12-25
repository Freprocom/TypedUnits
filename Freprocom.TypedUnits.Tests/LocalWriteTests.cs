using System.Globalization;
using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>What is written to locals, tuples and views of arrays, and what inherited members declare.</summary>
public sealed class LocalWriteTests
{
    [Fact]
    public Task LoopVariablesHaveTheirUnitsInTheBody() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] double[] metres, [Metre] Dictionary<int, double> byId, [Second] double seconds, [Count<Row>] int rows)
            {
                var t = 0.0;
                foreach (var f in metres) t += f;
                t += seconds; // TU0001

                var u = 0.0;
                foreach (var (_, value) in byId) u += value;
                u += seconds; // TU0001

                var v = 0;
                for (var i = 0; i < rows; i++) v += i;
                v += (int)seconds; // TU0001
            }
        }
        """);

    [Fact]
    public Task ATupleLiteralIsWrittenElementByElement() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] double[] metres, [Metre] double m, [Second] double s)
            {
                var acc = (Sum: 0.0, Max: 0.0);
                var other = (Count: 0, Sum: 0.0);
                var nested = (A: (B: 0.0, C: 0.0), D: 0.0);
                foreach (var f in metres)
                {
                    acc = (acc.Sum + f, Math.Max(acc.Max, f));
                    other = (other.Count + 1, other.Sum + f);
                    nested = ((nested.A.B + f, s), nested.D + s);
                }

                m = acc.Sum + acc.Max + other.Sum + nested.A.B;
                m = other.Count; // TU0002
                s = nested.A.C + nested.D;
                s = acc.Max; // TU0001
            }
        }
        """);

    [Fact]
    public Task AnAttributeOnATupleDescribesItsNumbers() => Analysis.CheckAsync("""
        class C
        {
            [Metre] (double, double) pair;
            [Metre] ((int, double) Inner, string Name) nested;
            [Metre] List<(double, double)> pairs = [];

            static void Take([Metre] double x) { }

            void M([Second] double s)
            {
                Take(pair.Item1);
                Take(nested.Inner.Item2);
                Take(nested.Name.Length); // TU0002
                s = pair.Item2; // TU0001
                pair.Item1 = s; // TU0001
                var (a, b) = pair;
                Take(a);
                s = b; // TU0001
                foreach (var (c, d) in pairs)
                {
                    Take(c);
                    s = d; // TU0001
                }
            }
        }
        """);

    [Fact]
    public Task AGroupWrittenIntoAGroupFitsElementByElement() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] double m, [Second] double s, double plain)
            {
                var t = (A: m, B: 0.0);
                t = (s, m); // TU0001
                t = (m, s); // TU0001
                t = (m, m);
                t = (plain, m); // TU0002
                var u = (m, s);
                t = u; // TU0001
                var named = new { Length = m };
                named = new { Length = s }; // TU0001
                (double, double)? maybe = null;
                maybe ??= (m, s);
            }
        }
        """);

    [Fact]
    public Task ViewsAndCopiesReachTheLocalBehindThem() => Analysis.CheckAsync("""
        class C
        {
            void M([Metre] double[] metres, [Metre] double m, [Second] double s)
            {
                var filled = new double[3];
                filled.AsSpan(1).Fill(m);
                s = filled[0]; // TU0001

                var tried = new double[3];
                metres.AsSpan().TryCopyTo(tried);
                s = tried[0]; // TU0001

                var sliced = new double[3];
                metres.AsSpan().CopyTo(sliced.AsSpan().Slice(1));
                s = sliced[0]; // TU0001

                var blocks = new double[3];
                Buffer.BlockCopy(metres, 0, blocks, 0, 24);
                s = blocks[0]; // TU0001

                var memory = new double[3];
                memory.AsMemory().Slice(1).Span.Fill(m);
                s = memory[0]; // TU0001

                var element = new double[3];
                element.AsSpan()[0] = m;
                s = element[0]; // TU0001

                var seconds = new double[3];
                Buffer.BlockCopy(metres, 0, seconds, 0, 24);
                seconds.AsSpan().Fill(s); // TU0001
            }
        }
        """);

    [Fact]
    public async Task AnInheritedImplementationIsReportedOnTheClassThatImplements()
    {
        const string source = """
            interface I
            {
                void Take([Metre] double m);
                [Metre] double Reach { get; }
                [return: Metre] double Width();
            }

            class A
            {
                public void Take([Second] double m) { }
                [Second] public double Reach => 0;
                [return: Second] public double Width() => default;
            }

            class Plainly
            {
                public void Take(double m) { }
                public double Reach => 0;
                public double Width() => 0;
            }

            class B : A, I { } // TU0001

            class Still : B { }

            class Fine : Plainly, I { }
            """;
        await Analysis.CheckAsync(source);
        var messages = (await Analysis.DiagnoseAsync(source)).Select(diagnostic => diagnostic.GetMessage(CultureInfo.InvariantCulture));
        Assert.Contains("parameter 'm' is Second (Test.cs:10), but parameter 'm' is Metre (Test.cs:3)", messages);
    }

    [Fact]
    public async Task TheReasonForAChangeIsAskedForInOneSentence()
    {
        var diagnostic = Assert.Single(await Analysis.DiagnoseAsync("""
            class C
            {
                void M([Count<Row>] int x) => x.As<Count<Trade>>();
            }
            """));

        Assert.Equal(
            "As changes 'x' from Count<Row> (parameter 'x', Test.cs:3) to Count<Trade> without a written reason in a comment '// Unit change: <reason>'",
            diagnostic.GetMessage(CultureInfo.InvariantCulture));
    }

    [Fact]
    public Task WhatIsPutThroughASpanOrAliasInItsOwnLocalIsInTheContainer() => Analysis.CheckAsync("""
        class C
        {
            static void Take([Metre] double[] x) { }
            static void Seconds([Second] double[] x) { }
            static void List([Metre] List<double> x) { }

            void M([Metre] double m, [Metre] double[] source, bool first)
            {
                var a = new double[3];
                var v = a.AsSpan();
                v.Fill(m);
                Take(a);
                Seconds(a); // TU0001

                var b = new double[3];
                var c = b;
                c[0] = m;
                Take(b);
                Seconds(b); // TU0001

                var d = new double[3];
                Span<double> e;
                e = d;
                var f = e.Slice(1);
                var g = f;
                g[0] = m;
                Take(d);
                Seconds(d); // TU0001

                var list = new List<double>();
                var same = list;
                same.Add(m);
                List(list);

                var h = new double[3];
                var (i, _) = (h, 0);
                Array.Copy(source, i, 1);
                Take(h);

                var j = new double[3];
                var k = j;
                while (first)
                {
                    k[0] = m;
                    k = j;
                }
                Take(j);
            }
        }
        """);
}
