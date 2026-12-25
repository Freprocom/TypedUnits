using System;
using System.Globalization;
using System.Text.Json;
using Freprocom.TypedUnits;

sealed class Usd : Unit;
sealed class Share : Unit;

sealed record Quote([Per<Usd, Share>] decimal Price, [Share] decimal Size);

static class Json
{
    // A feed that writes its numbers as strings. Whatever a number is in, the place it goes to says.
    [return: Same]
    public static decimal Number(JsonElement element, string name) =>
        decimal.Parse(element.GetProperty(name).GetString() ?? throw new FormatException(name), CultureInfo.InvariantCulture);
}

static class Program
{
    [return: Usd]
    static decimal Cost(Quote quote) => quote.Price * quote.Size;

    static void Main()
    {
        using var document = JsonDocument.Parse("""{ "price": "10.5", "size": "4", "fee": 0.25 }""");
        var root = document.RootElement;
        var quote = new Quote(Json.Number(root, "price"), Json.Number(root, "size").As<Share>());
        var fee = root.GetProperty("fee").GetDecimal();
        Console.WriteLine((Cost(quote) + fee).ToString(CultureInfo.InvariantCulture));
        Console.WriteLine(Cost(quote) + quote.Size); // TU0001
    }
}
