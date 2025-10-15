
using System.Text.Json;
using Abstractions;

namespace Sample.US;

public sealed class PriceProviderUS : IPriceProvider
{
    private readonly string _currency;
    private readonly decimal _vat;
    private readonly decimal _rate;

    public string Version => "1.0.0-us";

    public PriceProviderUS()
    {
        _currency = "USD";
        _vat = 0.0m;
        _rate = 1.0m;
    }

    public PriceProviderUS(JsonElement config)
    {
        _currency = config.TryGetProperty("currency", out var c) ? c.GetString()! : "USD";
        _vat = config.TryGetProperty("vat", out var v) ? v.GetDecimal() : 0m;
        _rate = config.TryGetProperty("rate", out var r) ? r.GetDecimal() : 1.0m;
    }

    public bool SelfTest() => Quote("FIB-TEST") > 0;

    public decimal Quote(string sku)
    {
        var basePrice = 1000m + (Math.Abs(sku.GetHashCode()) % 500);
        var withVat = basePrice * (1 + _vat);
        return Math.Round(withVat * _rate, 2);
    }

    public decimal Convert(decimal amount, string toCurrency)
        => Math.Round(amount * _rate, 2);
}
