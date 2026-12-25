using System;
using Freprocom.TypedUnits;

[Exact] sealed class Usd : Unit;
[Exact] sealed class Share : Unit;
[InRange(-1, 1)] sealed class Mcc<T> : Unit;
sealed class Trade;

sealed record Order([Share] double Quantity, [Per<Usd, Share>] double Price);   // TU0008
sealed record ExactOrder([Share] decimal Quantity, [Per<Usd, Share>] decimal Price);

static class Program
{
    // A size of 1.13 kept in a double is floored to 1.12.
    static double RoundDown(Order order) => Math.Floor(order.Quantity * 100) / 100;
    static decimal RoundDown(ExactOrder order) => Math.Floor(order.Quantity * 100) / 100;

    // "No score yet" written as a score that can't exist.
    [return: Mcc<Trade>] static double Best([Mcc<Trade>] double[] scores)
    {
        var best = -2.0;   // TU0006
        foreach (var score in scores) if (score > best) best = score;
        return best;
    }

    [return: Mcc<Trade>] static double? BestOrNone([Mcc<Trade>] double[] scores)
    {
        double? best = null;
        foreach (var score in scores) if (best is null || score > best) best = score;
        return best;
    }

    static void Main()
    {
        Console.WriteLine(RoundDown(new Order(1.13, 150)) + " " + RoundDown(new ExactOrder(1.13m, 150m)));
        Console.WriteLine(Best([0.2, 0.4]) + " " + BestOrNone([0.2, 0.4]));
    }
}
