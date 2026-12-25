# Freprocom.TypedUnits

Units of measure for C#, checked when you build.

You write the unit on an ordinary number. If dollars end up where shares belong, or margin is compared with the full value of an order, the build fails and names both units. When the program runs, the numbers are plain `decimal`, `double` or `int`: there is no wrapper type and nothing to convert.

```csharp
using Freprocom.TypedUnits;

sealed class Usd : Unit;
sealed class Share : Unit;

sealed record Order([Per<Usd, Share>] decimal Price, [Share] decimal Quantity);

static class Report
{
    [return: Usd]
    static decimal Value(Order order) => order.Price * order.Quantity;   // dollars per share × shares = dollars

    [return: Usd]
    static decimal Wrong(Order order) => order.Price + order.Quantity;   // error TU0001
}
```

## Install

```
dotnet add package Freprocom.TypedUnits
```

The package holds a small library with the attributes and the analyzer that checks them. It needs the .NET 10 SDK to build. The library itself targets .NET Standard 2.0.

## Before and after

### A kind is a unit too

Two counts are both `int`, but not the same thing. `Count<Trade>` and `Count<Row>` can't be mixed.

```csharp
// Before: compiles, and gives a wrong score
static double Precision(int hits, int misses) => (double)hits / (hits + misses);
var score = Precision(caughtTrades, missedRows);
```

```csharp
// After: error TU0001, missedRows is Count<Row>
static double Precision([Count<Trade>] int hits, [Count<Trade>] int misses) => (double)hits / (hits + misses);
var score = Precision(caughtTrades, missedRows);

sealed class Count<T> : Unit;
```

You only write units on fields, properties, parameters and return values. Locals take theirs from what they are given.

### Money stays exact

```csharp
[Exact] sealed class Usd : Unit;

sealed record Estimate([Usd] double Amount);   // error TU0008: use decimal or an integer
sealed record Payment([Usd] decimal Amount);   // fine
```

### Values that can't exist

```csharp
[InRange(-1, 1)] sealed class Correlation : Unit;

sealed class Search
{
    [Correlation] public double Best = -2.0;   // error TU0006
}
```

### Numbers from JSON or text

A number that was just read has no unit yet. It takes the one of the place it goes to. If several go into one call for different units, you say which is which, so that an exchange is found.

```csharp
static Order Unsaid(JsonElement json)
{
    var price = json.GetProperty("price").GetDecimal();
    var quantity = json.GetProperty("quantity").GetDecimal();
    return new Order(price, quantity);                         // error TU0011: which is which?
}

static Order Said(JsonElement json)
{
    var price = json.GetProperty("price").GetDecimal();
    var quantity = json.GetProperty("quantity").GetDecimal();
    return new Order(price.As<Per<Usd, Share>>(), quantity);   // fine
}

static Order Exchanged(JsonElement json)
{
    var price = json.GetProperty("price").GetDecimal();
    var quantity = json.GetProperty("quantity").GetDecimal();
    return new Order(quantity, price.As<Per<Usd, Share>>());   // error TU0001
}
```

Your own parser says the same with one line:

```csharp
[return: Same]
static decimal Number(JsonElement json, string name) => json.GetProperty(name).GetDecimal();
```

### Changing a unit

`As` changes the unit and leaves the number alone. If the number had another unit before, you write down why.

```csharp
var trades = rows.As<Count<Trade>>(); // Unit change: the file has one row for each trade
```

### Strict mode

```csharp
[assembly: StrictUnits]
```

Then every number in a record, and every number visible outside the assembly, needs a unit. `[Plain]` says that it has none on purpose.

## What it finds

| Error | Meaning |
|---|---|
| TU0001 | Two different units are mixed |
| TU0002 | A number without a unit is used where one is declared |
| TU0003 | Strict mode: a number in a record or a public place has no unit |
| TU0004 | A `// Unit change:` comment that explains nothing |
| TU0005 | `As` changes a unit without a written reason |
| TU0006 | A constant outside the range of its unit |
| TU0007 | A range that holds no value |
| TU0008 | An exact unit, such as money, in a `float` or `double` |
| TU0009 | The library is referenced twice, so nothing can be checked |
| TU0010 | A unit that can't be read, for example two on one number |
| TU0011 | Several numbers without a unit go to different units in one call |

It follows units through arithmetic, locals, lambdas, LINQ, tuples, dictionaries, generic methods and `ref` and `out` arguments. The elements of a tuple get theirs by name: `[return: Usd(Element = "Fee")]`.

## What it doesn't find

- **A wrong value in the right unit.** A limit of 500 dollars that should be 50 is fine for the analyzer.
- **A wrong declaration.** If you write `[Usd]` on a number of euros, it believes you.
- **A forgotten scale.** Cents used as dollars are found only if cents are a unit of their own.
- **A comparison with a literal.** `if (quantity <= 0)` is allowed for every unit.
- **A number that leaves for a place without a unit,** such as a log line. Strict mode asks for units in your own public places, not in other people's code.
- **Some exchanges of numbers that were just read:** the key and the value in `prices[key] = value`, and assignments by name, such as `new Order { Price = quantity }`.
- **Anything at run time.** Ranges are checked for constants only.

Now and then it asks for an `As` that you know isn't needed, for example on the keys of a dictionary that you filled with numbers just read.

## License

MIT. Free for everyone.

Check out [Supprocom](https://github.com/Supprocom).
