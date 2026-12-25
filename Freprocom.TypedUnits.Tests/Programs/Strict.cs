using System;
using System.Linq;
using Freprocom.TypedUnits;

[assembly: StrictUnits]

public sealed class Usd : Unit;
public sealed class Lot : Unit;
public sealed class Count<T> : Unit;
public sealed class Trade;
public sealed class Row;

public sealed record Fill([Per<Usd, Lot>] decimal Price, [Lot] decimal Quantity);

public static class Book
{
    public const decimal MaxMargin = 5000m;   // TU0003

    [return: Usd]
    public static decimal Value(Fill[] fills) => fills.Sum(fill => fill.Price * fill.Quantity);

    [return: Plain]
    public static double Share([Count<Trade>] int hits, [Count<Trade>] int trades) => (double)hits / trades;
}

internal static class Program
{
    private static void Report([Count<Row>] int rows, [Count<Trade>] int caught)
    {
        var trades = rows.As<Count<Trade>>(); // Unit change: the file has one row for each trade
        var missed = (rows - 1).As<Count<Trade>>();   // TU0005
        Console.WriteLine(Book.Share(caught, trades) + Book.Share(missed, trades));
    }

    private static void Main()
    {
        Report(40, 10);
        Console.WriteLine(Book.Value([new Fill(150m, 2m)]) + Book.MaxMargin); // TU0002
    }
}
