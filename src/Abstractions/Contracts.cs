
namespace Abstractions;

public interface IPlugin
{
    string Version { get; }
    bool SelfTest();
}

public interface IPriceProvider : IPlugin
{
    decimal Quote(string sku);
    decimal Convert(decimal amount, string toCurrency);
}
