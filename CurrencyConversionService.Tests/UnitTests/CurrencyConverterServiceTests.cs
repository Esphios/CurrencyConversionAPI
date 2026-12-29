using CurrencyConversionService.Helpers;
using CurrencyConversionService.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using RichardSzalay.MockHttp;
using System.Globalization;

namespace CurrencyConversionService.Tests.UnitTests;

public class CurrencyConverterServiceTests
{
    private readonly IMemoryCache _cache;
    private readonly MockHttpMessageHandler _httpMessageHandler;
    private readonly HttpClient _httpClient;
    private readonly Mock<IConfiguration> _configurationMock;
    private readonly Mock<ILogger<CurrencyConverterService>> _loggerMock;
    private readonly CurrencyConverterService _service;

    public CurrencyConverterServiceTests()
    {
        _cache = new MemoryCache(new MemoryCacheOptions());
        _httpMessageHandler = new MockHttpMessageHandler();
        _httpClient = new HttpClient(_httpMessageHandler);
        _configurationMock = new Mock<IConfiguration>();
        _loggerMock = new Mock<ILogger<CurrencyConverterService>>();
        _service = new CurrencyConverterService(_cache, _httpClient, _configurationMock.Object, _loggerMock.Object);
    }

    [Fact]
    public async Task ConvertAsync_Success()
    {
        // Arrange
        string fromCurrency = "USD";
        string toCurrency = "EUR";
        decimal amount = 100m;
        Dictionary<string, decimal> rates = new()
        {
            { "USD", 1.2m },
            { "EUR", 1m }
        };
        _ = _cache.Set("Rates", rates, TimeSpan.FromHours(24));

        // Act
        decimal result = await _service.ConvertAsync(fromCurrency, toCurrency, amount);

        // Assert
        Assert.Equal(83.33m, result, 2);
    }

    [Fact]
    public async Task ConvertAsync_CacheFallback()
    {
        // Arrange
        string fromCurrency = "USD";
        string toCurrency = "EUR";
        decimal amount = 100m;

        string xmlResponse = @"<gesmes:Envelope xmlns:gesmes='http://www.gesmes.org/xml/2002-08-01' xmlns='http://www.ecb.int/vocabulary/2002-08-01/eurofxref'>
            <Cube>
                <Cube time='2023-07-20'>
                    <Cube currency='USD' rate='1.2'/>
                    <Cube currency='EUR' rate='1'/>
                </Cube>
            </Cube>
            </gesmes:Envelope>";

        _ = _httpMessageHandler.When("http://example.com").Respond("application/xml", xmlResponse);
        _ = _configurationMock.Setup(c => c["CurrencyConverter:EcbRatesUrl"]).Returns("http://example.com");

        // Act
        decimal result = await _service.ConvertAsync(fromCurrency, toCurrency, amount);

        // Assert
        Assert.Equal(83.33m, result, 2);
    }

    [Fact]
    public async Task GetRatesAsync_UsesCache()
    {
        // Arrange
        Dictionary<string, decimal> rates = new()
        {
            { "USD", 1.2m },
            { "EUR", 1m }
        };
        _ = _cache.Set("Rates", rates, TimeSpan.FromHours(24));

        // Act
        Dictionary<string, decimal> result = await _service.GetRatesAsync();

        // Assert
        Assert.Equal(rates, result);
    }

    [Fact]
    public async Task GetRatesAsync_ForceUpdate()
    {
        // Arrange
        string xmlResponse = @"<gesmes:Envelope xmlns:gesmes='http://www.gesmes.org/xml/2002-08-01' xmlns='http://www.ecb.int/vocabulary/2002-08-01/eurofxref'>
            <Cube>
                <Cube time='2023-07-20'>
                    <Cube currency='USD' rate='1.2'/>
                    <Cube currency='EUR' rate='1'/>
                </Cube>
            </Cube>
            </gesmes:Envelope>";

        _ = _httpMessageHandler.When("http://example.com").Respond("application/xml", xmlResponse);
        _ = _configurationMock.Setup(c => c["CurrencyConverter:EcbRatesUrl"]).Returns("http://example.com");

        // Act
        Dictionary<string, decimal> result = await _service.GetRatesAsync(true);

        // Assert
        Assert.Equal(1.2m, result["USD"]);
        Assert.Equal(1m, result["EUR"]);
    }

    [Fact]
    public async Task ConvertAsync_ThrowsException_WhenRatesUnavailable()
    {
        // Arrange
        string fromCurrency = "USD";
        string toCurrency = "EUR";
        decimal amount = 100m;

        _ = _httpMessageHandler.When("http://example.com").Throw(new HttpRequestException());
        _ = _configurationMock.Setup(c => c["CurrencyConverter:EcbRatesUrl"]).Returns("http://example.com");

        // Act & Assert
        _ = await Assert.ThrowsAsync<CurrencyConversionException>(() => _service.ConvertAsync(fromCurrency, toCurrency, amount));
    }

    [Fact]
    public async Task ConvertAsync_ThrowsException_ForInvalidCurrency()
    {
        // Arrange
        string fromCurrency = "INVALID";
        string toCurrency = "EUR";
        decimal amount = 100m;
        Dictionary<string, decimal> rates = new()
        {
            { "USD", 1.2m },
            { "EUR", 1m }
        };
        _ = _cache.Set("Rates", rates, TimeSpan.FromHours(24));

        // Act & Assert
        _ = await Assert.ThrowsAsync<CurrencyConversionException>(() => _service.ConvertAsync(fromCurrency, toCurrency, amount));
    }

    [Fact]
    public async Task GetRatesAsync_ThrowsException_ForInvalidXmlResponse()
    {
        // Arrange
        string invalidXmlResponse = "<invalid>";
        _ = _httpMessageHandler.When("http://example.com").Respond("application/xml", invalidXmlResponse);
        _ = _configurationMock.Setup(c => c["CurrencyConverter:EcbRatesUrl"]).Returns("http://example.com");

        // Act & Assert
        _ = await Assert.ThrowsAsync<CurrencyConversionException>(() => _service.GetRatesAsync(true));
    }

    [Fact]
    public async Task GetRatesAsync_ThrowsException_WhenCacheAndServiceFail()
    {
        // Arrange
        _ = _httpMessageHandler.When("http://example.com").Throw(new HttpRequestException());
        _ = _configurationMock.Setup(c => c["CurrencyConverter:EcbRatesUrl"]).Returns("http://example.com");

        // Act & Assert
        _ = await Assert.ThrowsAsync<CurrencyConversionException>(() => _service.GetRatesAsync());
    }

    [Fact]
    public async Task GetRatesAsync_CacheExpiry()
    {
        // Arrange
        Dictionary<string, decimal> initialRates = new()
        {
            { "USD", 1.2m },
            { "EUR", 1m }
        };
        _ = _cache.Set("Rates", initialRates, TimeSpan.FromSeconds(1));

        string xmlResponse = @"<gesmes:Envelope xmlns:gesmes='http://www.gesmes.org/xml/2002-08-01' xmlns='http://www.ecb.int/vocabulary/2002-08-01/eurofxref'>
            <Cube>
                <Cube time='2023-07-20'>
                    <Cube currency='USD' rate='1.3'/>
                    <Cube currency='EUR' rate='1'/>
                </Cube>
            </Cube>
            </gesmes:Envelope>";

        _ = _httpMessageHandler.When("http://example.com").Respond("application/xml", xmlResponse);
        _ = _configurationMock.Setup(c => c["CurrencyConverter:EcbRatesUrl"]).Returns("http://example.com");

        // Wait for the cache to expire
        await Task.Delay(1500);

        // Act
        Dictionary<string, decimal> result = await _service.GetRatesAsync();

        // Assert
        Assert.Equal(1.3m, result["USD"]);
        Assert.Equal(1m, result["EUR"]);
    }

    [Theory]
    [InlineData("usd", "eur")]
    [InlineData("Usd", "EUR")]
    public async Task ConvertAsync_IgnoresCurrencyCase(string fromCurrency, string toCurrency)
    {
        // Arrange
        const string xml = @"<Envelope><Cube currency='USD' rate='1.2' /></Envelope>";
        _ = _httpMessageHandler.When("http://example.com").Respond("application/xml", xml);
        _ = _configurationMock.Setup(c => c["CurrencyConverter:EcbRatesUrl"]).Returns("http://example.com");

        // Act
        decimal result = await _service.ConvertAsync(fromCurrency, toCurrency, 100m);

        // Assert
        Assert.Equal(83.33m, result, 2);
    }

    [Fact]
    public async Task GetUnavailableCurrenciesAsync_ReturnsDistinctCodesWithoutRate()
    {
        // Arrange
        const string xml = @"<Envelope><Cube currency='USD' rate='1.2' /></Envelope>";
        _ = _httpMessageHandler.When("http://example.com").Respond("application/xml", xml);
        _ = _configurationMock.Setup(c => c["CurrencyConverter:EcbRatesUrl"]).Returns("http://example.com");

        // Act
        string[] result = await _service.GetUnavailableCurrenciesAsync(["usd", "EUR", "BGN", "bgn", "5"]);

        // Assert
        Assert.Equal(["BGN", "5"], result);
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("pt-BR")]
    public void ParseRates_UsesInvariantDecimalSeparator(string cultureName)
    {
        CultureInfo previousCulture = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(cultureName);
            const string xml = @"<Envelope><Cube currency='USD' rate='1.2' /></Envelope>";

            Dictionary<string, decimal> rates = CurrencyConverterService.ParseRates(xml);

            Assert.Equal(1.2m, rates["USD"]);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

}