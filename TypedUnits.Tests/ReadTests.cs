using Xunit;

namespace TypedUnits.Tests;

/// <summary>A number straight from a reading call of the .NET library has no unit yet and takes a declared one.</summary>
public sealed class ReadTests
{
    [Fact]
    public Task EveryReadingCall() => Analysis.CheckAsync("""
        using System.Buffers.Binary;
        using System.Data;
        using System.Data.Common;
        using System.Globalization;
        using System.IO;
        using System.Numerics;
        using System.Text.Json;
        using System.Text.Json.Nodes;

        sealed class Usd : Unit;

        class C
        {
            [Usd] decimal fee;
            [Usd] double rate;
            [Usd] int cents;
            [Usd] BigInteger big;

            void Parsing(string s, object o)
            {
                fee = decimal.Parse(s, CultureInfo.InvariantCulture);
                cents = int.Parse(s);
                big = BigInteger.Parse(s);
                rate = double.TryParse(s, out this.rate) ? rate : 0;
                decimal.TryParse(s, CultureInfo.InvariantCulture, out fee);
                BigInteger.TryParse(s, out big);
                fee = Convert.ToDecimal(s);
                fee = Convert.ToDecimal(o, CultureInfo.InvariantCulture);
                cents = Convert.ToInt32(s, 16);
            }

            void Out(JsonValue value)
            {
                value.TryGetValue<decimal>(out var got);
                fee = got;
            }

            async Task Json(JsonElement element, JsonNode node, JsonValue value, Stream stream)
            {
                fee = element.GetDecimal();
                cents = element.GetProperty("cents").GetInt32();
                rate = element.GetDouble();
                element.TryGetDecimal(out fee);
                element.TryGetInt32(out cents);
                fee = node.GetValue<decimal>();
                fee = node["price"]!.GetValue<decimal>();
                fee = value.GetValue<decimal>();
                value.TryGetValue(out fee);
                value.TryGetValue<int>(out cents);
                fee = (decimal)node;
                fee = (decimal?)node["price"] ?? 0;
                fee = JsonSerializer.Deserialize<decimal>("1");
                fee = JsonSerializer.Deserialize<decimal?>("1") ?? 0;
                fee = element.Deserialize<decimal>();
                fee = await JsonSerializer.DeserializeAsync<decimal>(stream);
            }

            void Tokens(ref Utf8JsonReader reader)
            {
                fee = reader.GetDecimal();
                reader.TryGetInt32(out cents);
            }

            async Task Rows(IDataRecord record, DbDataReader rows, IDataReader data, DataTableReader table)
            {
                // A reader of a provider overrides the methods of DbDataReader.
                fee = table.GetDecimal(0);
                fee = record.GetDecimal(0);
                cents = record.GetInt32(1);
                rate = data.GetDouble(2);
                fee = rows.GetDecimal(0);
                fee = rows.GetFieldValue<decimal>(0);
                fee = await rows.GetFieldValueAsync<decimal>(0);
            }

            void Bytes(BinaryReader reader, byte[] bytes)
            {
                fee = reader.ReadDecimal();
                cents = reader.ReadInt32();
                rate = BinaryPrimitives.ReadDoubleLittleEndian(bytes);
                cents = BinaryPrimitives.ReadInt32BigEndian(bytes);
                BinaryPrimitives.TryReadInt32LittleEndian(bytes, out cents);
                cents = BitConverter.ToInt32(bytes, 0);
                rate = BitConverter.ToDouble(bytes);
            }

            void ByName(string[] texts, [Usd] decimal[] fees)
            {
                fees = texts.Select(decimal.Parse).ToArray();
                fees = texts.Select(text => decimal.Parse(text)).ToArray();
            }
        }
        """);

    [Fact]
    public Task NumbersWithAMeaningOfTheirOwnAreNotOpen() => Analysis.CheckAsync("""
        using System.Globalization;

        sealed class Usd : Unit;

        static class Mine
        {
            public static decimal Parse(string s) => 1;
        }

        class C
        {
            [Usd] decimal fee;
            [Usd] int count;

            void M(List<int> list, string s, DateTime day, TimeSpan span, Random random, bool flag, [Count<Row>] int rows)
            {
                count = list.Count; // TU0002
                count = s.Length; // TU0002
                count = random.Next(); // TU0002
                count = day.Day; // TU0002
                fee = (decimal)span.TotalSeconds; // TU0002
                fee = Mine.Parse(s); // TU0002
                fee = Convert.ToDecimal(flag); // TU0002
                fee = Convert.ToDecimal(rows); // TU0001
                var listed = System.Text.Json.JsonSerializer.Deserialize<List<decimal>>(s) ?? [];
                fee = listed[0]; // TU0002
            }
        }
        """);

    [Fact]
    public Task WhatStaysOpen() => Analysis.CheckAsync("""
        sealed class Usd : Unit;

        class C
        {
            [Usd] decimal fee;
            [Usd] decimal? maybe;
            [Usd] double rate;

            static decimal? Nothing => null;

            void M(string s, bool flag, int choice)
            {
                maybe = flag ? decimal.Parse(s) : null;
                fee = (maybe = decimal.Parse(s)) ?? 0;
                fee = flag ? decimal.Parse(s) : decimal.Parse(s);
                fee = choice switch { 0 => decimal.Parse(s), 1 => int.Parse(s), _ => 0 };
                fee = (decimal)double.Parse(s);
                rate = Convert.ToDouble(decimal.Parse(s));
                fee = -decimal.Parse(s);
                fee = +decimal.Parse(s);
                fee = Math.Abs(decimal.Parse(s));
                fee = Math.Min(decimal.Parse(s), 100);
                fee = Math.Max(0, Math.Max(decimal.Parse(s), decimal.Parse(s)));
                fee = decimal.Parse(s) * 100;
                fee = 100 * decimal.Parse(s);
                fee = decimal.Parse(s) / 100;
                maybe = int.TryParse(s, out this.fee2) ? fee2 : null;
                fee = maybe.Value;
                fee = decimal.Parse(s).CompareTo(0) > 0 ? double.Parse(s) > 0 ? 1 : 2 : (decimal)float.Parse(s);
                fee = ((decimal?)decimal.Parse(s)).GetValueOrDefault();
            }

            [Usd] int fee2;
        }
        """);

    [Fact]
    public Task TakesTheUnitOfWhatItMeets() => Analysis.CheckAsync("""
        sealed class Usd : Unit;
        sealed class Eur : Unit;

        class C
        {
            void M(string s, bool flag, [Usd] decimal usd, [Usd] decimal? maybe, [Eur] decimal eur)
            {
                usd = decimal.Parse(s) + usd;
                usd = usd - decimal.Parse(s);
                usd = maybe ?? decimal.Parse(s);
                usd = flag ? decimal.Parse(s) : usd;
                usd = decimal.Parse(s) * usd;
                flag = decimal.Parse(s) > usd;
                eur = decimal.Parse(s) + usd; // TU0001
                eur = maybe ?? decimal.Parse(s); // TU0001
                eur = flag ? decimal.Parse(s) : usd; // TU0001
                eur = decimal.Parse(s) * usd; // TU0001
                eur = Math.Max(decimal.Parse(s), usd); // TU0001
            }
        }
        """);

    [Fact]
    public Task OtherArithmeticGivesNoUnit() => Analysis.CheckAsync("""
        sealed class Usd : Unit;

        class C
        {
            [Usd] decimal fee;

            void M(string s, string[] texts)
            {
                fee = decimal.Parse(s) * decimal.Parse(s); // TU0002
                fee = decimal.Parse(s) / decimal.Parse(s); // TU0002
                fee = decimal.Parse(s) + decimal.Parse(s); // TU0002
                fee = decimal.Parse(s) - 1; // TU0002
                fee = decimal.Parse(s) % 10; // TU0002
                fee = 100 / decimal.Parse(s); // TU0002
                fee = int.Parse(s) << 2; // TU0002
                fee = ~int.Parse(s); // TU0002
                fee = Math.Round(decimal.Parse(s), 2); // TU0002
                fee = Math.Floor(decimal.Parse(s)); // TU0002
                fee = (decimal)Math.Sqrt(double.Parse(s)); // TU0002
                fee = Math.Clamp(decimal.Parse(s), 0, 1); // TU0002
                fee = texts.Select(decimal.Parse).Sum(); // TU0002
                fee = texts.Select(text => decimal.Parse(text)).Average(); // TU0002
                fee = texts.Sum(text => decimal.Parse(text)); // TU0002
                fee = texts.Select(decimal.Parse).Max();
            }
        }
        """);

    [Fact]
    public Task ConstantsChosenBesideItAreHeldAgainstTheRange() => Analysis.CheckAsync("""
        [InRange(0, 100)] sealed class Percent : Unit;

        class C
        {
            [Percent] decimal share;

            void M(string s, decimal? maybe, bool flag)
            {
                share = flag ? decimal.Parse(s) : 100;
                share = flag ? decimal.Parse(s) : 200; // TU0006
                share = flag ? 101 : decimal.Parse(s) * 200; // TU0006
            }
        }
        """);

    [Fact]
    public Task EveryDeclaredPlace() => Analysis.CheckAsync("""
        sealed class Usd : Unit;

        record Level([Usd] decimal Price, decimal Size);

        class C
        {
            [Usd] decimal field = decimal.Parse("1");
            [Usd] decimal Property { get; set; } = decimal.Parse("1");
            [Usd] List<decimal> fees = [];
            [Plain] decimal plain;

            static void Take([Usd] decimal value) { }

            [return: Usd] static decimal Give(string s) => decimal.Parse(s);

            [return: Usd(Element = "Fee")]
            static (decimal Fee, int Count) Pair(string s) => (decimal.Parse(s), 1);

            void M(string s, bool flag)
            {
                Property = decimal.Parse(s);
                Take(decimal.Parse(s));
                fees.Add(decimal.Parse(s));
                fees[0] = decimal.Parse(s);
                fees = [decimal.Parse(s), decimal.Parse(s)];
                fees = new List<decimal> { decimal.Parse(s) };
                field += decimal.Parse(s);
                plain = decimal.Parse(s);
                var level = new Level(decimal.Parse(s), 1);
                level = level with { Price = decimal.Parse(s) };
                (field, Property) = (decimal.Parse(s), decimal.Parse(s));
            }
        }
        """);
}
