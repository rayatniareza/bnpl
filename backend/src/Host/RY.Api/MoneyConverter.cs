using System.Text.Json;
using System.Text.Json.Serialization;
using RY.SharedKernel;
using System.Globalization;

namespace RY.Api;

internal sealed class MoneyConverter : JsonConverter<Money>
{
    public override Money Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var doc = JsonDocument.ParseValue(ref reader);
        var obj = doc.RootElement;
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty("currency", out var currency) ||
            currency.ValueKind != JsonValueKind.String || currency.GetString() != "IRR" ||
            !obj.TryGetProperty("amountRial", out var amount) || amount.ValueKind != JsonValueKind.String ||
            !long.TryParse(amount.GetString(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var rial) ||
            rial.ToString(CultureInfo.InvariantCulture) != amount.GetString()) throw new JsonException("Invalid IRR amount.");
        return new Money(rial);
    }

    public override void Write(Utf8JsonWriter writer, Money value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("amountRial", value.AmountRial.ToString(CultureInfo.InvariantCulture));
        writer.WriteString("currency", value.Currency);
        writer.WriteEndObject();
    }
}
