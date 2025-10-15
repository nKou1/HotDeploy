
using System.Text.Json;
using Abstractions;

namespace Sample.CN;

public sealed class PriceProviderCN : IPriceProvider
{
    private readonly string _currency;
    private readonly decimal _vat;
    private readonly decimal _rate;

    public string Version => "1.0.0-cn";

    public PriceProviderCN()
    {
        _currency = "CNY";
        _vat = 0.13m;
        _rate = 7.2m;
    }

    public PriceProviderCN(JsonElement config)
    {
        _currency = config.TryGetProperty("currency", out var c) ? c.GetString()! : "CNY";
        _vat = config.TryGetProperty("vat", out var v) ? v.GetDecimal() : 0.13m;
        _rate = config.TryGetProperty("rate", out var r) ? r.GetDecimal() : 7.2m;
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
