using Xunit;

namespace Freprocom.TypedUnits.Tests;

/// <summary>The passes over a member end, also where a local is written from itself.</summary>
public sealed class PassEndTests
{
    /// <summary>A member that takes passes without end is stopped, which fails the test.</summary>
    private const int Patience = 60_000;

    /// <summary>A key that is written back into its own dictionary doesn't grow with each pass.</summary>
    [Fact(Timeout = Patience)]
    public Task KeysWrittenBackIntoTheirDictionary() => Analysis.CheckAsync("""
        sealed class C
        {
            void M([Metre] decimal width)
            {
                var index = new Dictionary<decimal, decimal>();
                var last = width;
                foreach (var (name, _) in index) last = name;
                index[last] = width.As<Second>(); // TU0005
            }
        }
        """).WaitAsync(TestContext.Current.CancellationToken);

    [Fact(Timeout = Patience)]
    public Task ATypeThatHoldsItself() => Analysis.CheckAsync("""
        sealed class Node : List<(Node? Next, decimal Weight)>;

        sealed class C
        {
            void M([Metre] decimal width)
            {
                var node = new Node { (null, width) };
                var (_, weight) = node[0];
                Take(weight); // TU0001
            }

            void Take([Second] decimal value) { }
        }
        """).WaitAsync(TestContext.Current.CancellationToken);

    /// <summary>A local keeps the units as deep as its type goes.</summary>
    [Fact(Timeout = Patience)]
    public Task UnitsInsideTheElementsOfALocal() => Analysis.CheckAsync("""
        sealed class C
        {
            void M([Metre] decimal width)
            {
                var nested = new { Outer = new { Inner = new { Length = width } } };
                var again = nested;
                Take(again.Outer.Inner.Length); // TU0001

                var rows = new[] { ((width, width), width) };
                Take(rows[0].Item1.Item1); // TU0001
            }

            void Take([Second] decimal value) { }
        }
        """).WaitAsync(TestContext.Current.CancellationToken);
}
