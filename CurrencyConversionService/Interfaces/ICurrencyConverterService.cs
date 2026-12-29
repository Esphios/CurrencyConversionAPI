using System.Collections.Generic;
using System.Threading.Tasks;

namespace CurrencyConversionService.Interfaces;

public interface ICurrencyConverterService
{
    Task<decimal> ConvertAsync(string fromCurrency, string toCurrency, decimal amount);
    Task<string[]> GetUnavailableCurrenciesAsync(IEnumerable<string> currencies);
    Task UpdateBulkRatesAsync();
}
