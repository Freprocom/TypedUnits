using System;
using System.Linq;
using Freprocom.TypedUnits;

// Units and kinds: ordinary classes, written on ordinary numbers.
sealed class Count<T> : Unit;
sealed class Usd<T> : Unit;
sealed class Dollars : Unit;
sealed class DailyReturn : Unit;
sealed class Share : Unit;

sealed class Trade;
sealed class Row;
sealed class RowInFold;
sealed class RowInAllFolds;
sealed class Notional;
sealed class Margin;

sealed record Signals([Count<Trade>] int CaughtTrades, [Count<Trade>] int FalseTrades, [Count<Row>] int MissedRows, [Count<Row>] int QuietRows, [Count<Trade>] int MissedTrades, [Count<Trade>] int QuietTrades);
sealed record Order([Per<Usd<Notional>, Share>] decimal Price, [Share] decimal Quantity);
sealed record Limits([Usd<Margin>] decimal MaxMargin, [Per<Usd<Notional>, Usd<Margin>>] decimal Leverage);
sealed record Account([Dollars] double[] DailyProfits, [DailyReturn] double[] DailyReturns);
sealed class Fold { [Count<RowInFold>] public int Rows; }

static class Program
{
    // The score counted hits per trade, but misses per row.
    static double Score(Signals s) => Mcc(s.CaughtTrades, s.FalseTrades,
        s.MissedRows,   // TU0001
        s.QuietRows);   // TU0001

    // A margin cap compared with the full value of the order.
    static bool IsTooLarge(Order order, Limits limits)
    {
        var value = order.Price * order.Quantity;
        var cap = limits.MaxMargin;
        return value > cap;                       // TU0001
    }

    // One fold's row count overwritten with the count of all folds.
    static void Load(Fold fold, [Count<RowInAllFolds>] int validationRows) => fold.Rows = validationRows;   // TU0001

    // Sharpe ratio calculated from dollars instead of returns.
    static double Risk(Account account) => Sharpe(account.DailyProfits);   // TU0001

    // The Matthews correlation of four counts of one kind.
    static double Mcc([Same] int tp, [Same] int fp, [Same] int fn, [Same] int tn) =>
        ((double)tp * tn - (double)fp * fn) / Math.Sqrt((double)(tp + fp) * (tp + fn) * (tn + fp) * (tn + fn));

    static double Sharpe([DailyReturn] double[] returns)
    {
        var mean = returns.Average();
        var squares = 0.0;
        foreach (var day in returns)
        {
            squares += (day - mean) * (day - mean);
        }

        return mean / Math.Sqrt(squares / returns.Length);
    }

    static void Main()
    {
        var fold = new Fold();
        Load(fold, 120);
        Console.WriteLine(Score(new Signals(40, 10, 900, 9000, 20, 30)));
        Console.WriteLine(IsTooLarge(new Order(150m, 100m), new Limits(5000m, 4m)));
        Console.WriteLine(fold.Rows);
        Console.WriteLine(Risk(new Account([100.0, -50.0, 75.0], [0.01, -0.005, 0.0075])));
    }
}
