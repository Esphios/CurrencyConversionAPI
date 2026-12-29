# Currency Conversion API

An ASP.NET Core service for converting batches of monetary values using the European Central Bank's daily reference rates.

The project focuses on external-service integration, cache behavior, graceful fallback, dependency injection, and automated tests.

## Highlights

- ASP.NET Core API on .NET 10
- Batch conversion between supported currencies
- ECB XML feed integration through `HttpClient`
- 24-hour in-memory cache
- Explicit rate refresh endpoint
- Cached-rate fallback when the ECB feed is unavailable
- Unit tests with xUnit, Moq, and MockHttp

## Conversion flow

```mermaid
flowchart LR
    Client --> API[Conversion API]
    API --> Cache{Rates cached?}
    Cache -->|Yes| Convert[Convert values]
    Cache -->|No| ECB[ECB rate feed]
    ECB --> Cache
    Cache --> Convert
```

ECB rates use EUR as their base. The service adds `EUR = 1` and converts between two currencies through their relative rates.

## Endpoints

| Method | Endpoint | Purpose |
| --- | --- | --- |
| `POST` | `/api/currencyconverter/convert` | Convert a batch of values |
| `POST` | `/api/currencyconverter/update-rates` | Force a rate refresh |

Example request:

```json
[
  {
    "fromCurrency": "USD",
    "toCurrency": "EUR",
    "amount": 100
  }
]
```

Currency codes are case-insensitive. Codes that are invalid, or that have no rate in the current ECB feed, produce a `400 Bad Request` response listing them.

## Cache and resilience

Rates are kept in process memory for 24 hours. A forced update bypasses the normal cache read.

If fetching or parsing the ECB feed fails:

1. the error is logged;
2. an existing cached rate set is returned;
3. if no cached rates exist, the service raises a conversion exception.

This is a stale-cache fallback, not persistent disaster recovery. Restarting the process clears the cache.

## Running locally

Requirements:

- .NET 10 SDK
- Internet access to the configured ECB endpoint

```bash
git clone https://github.com/Esphios/CurrencyConversionAPI.git
cd CurrencyConversionAPI
dotnet restore
dotnet build --configuration Release
dotnet run --project CurrencyConversionService
```

The ECB URL is configured at `CurrencyConverter:EcbRatesUrl` in `appsettings.json`.

## Running with Docker

Requirements:

- Docker Engine with Docker Compose
- Internet access to download container images and reach the ECB feed

Build and start the API:

```bash
docker compose up --build --detach
```

Once the container is healthy, open:

- Swagger UI: <http://localhost:8080/>
- Health check: <http://localhost:8080/health>

Inspect status and logs:

```bash
docker compose ps
docker compose logs --follow api
```

Stop the API:

```bash
docker compose down
```

The workflow stores no persistent container data. Exchange rates remain in the
process-local memory cache and are lost whenever the container is recreated or
restarted.

Copy `.env.example` to `.env` to customize the host port or ECB endpoint:

```dotenv
CURRENCY_API_PORT=8080
ECB_RATES_URL=https://www.ecb.europa.eu/stats/eurofxref/eurofxref-daily.xml
```

Compose passes `ECB_RATES_URL` to the ASP.NET Core setting
`CurrencyConverter:EcbRatesUrl`. Do not place secrets in `.env`; this API does
not currently require credentials.

## Tests

```bash
dotnet test --configuration Release
```

The test project uses xUnit v3, Moq, MockHttp, and Coverlet.

## Performance

Measured on one laptop (Intel Core i5-10500H, 12 threads, Windows 11, .NET 10 Release build), with the load generator running on the same machine:

| Scenario | Result |
| --- | --- |
| Single conversion, rates cached | 0.30 ms median, 0.35 ms p95 |
| Rate refresh from the ECB feed | about 200 ms median |
| 32 concurrent clients, 1 conversion per request | about 13,800 requests/s, 2.5 ms p95 |
| 32 concurrent clients, 100 conversions per request | about 8,900 requests/s (890,000 conversions/s), 4.1 ms p95 |

Load figures are the median of three 5-second rounds. They describe this setup, not a production deployment. The cache keeps the ECB round trip out of normal requests.

To reproduce, start the API and run:

```bash
node benchmarks/run.mjs http://localhost:8080
```

## Known limitations

- The cache is local to one process and is not shared across replicas.
- Cached data is lost when the process restarts.
- The refresh endpoint is not protected by authentication.
- Batch items are converted sequentially.
- ECB reference rates are not real-time trading rates.

## License

Distributed under the MIT License. See [`LICENSE`](LICENSE).
