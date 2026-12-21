# PostgreSQL and Redis integration tests

The tests use Testcontainers to start temporary PostgreSQL 17 and Redis 7 containers. They apply the application's EF Core migrations automatically and create their own test data. The development database and running application are not required.

## Run

Install the .NET 10 SDK and start Docker Desktop with Linux containers. Run the tests from the repository root.

```powershell
dotnet test ./DatabasesForDevelopers.Tests/DatabasesForDevelopers.Tests.csproj
```

The test project is already included in the solution. Testcontainers uses automatically assigned ports and removes the containers after the test collections complete. There is no need to start Docker Compose or apply the migrations manually.

To run just the delayed refresh experiment, use the following command.

```powershell
dotnet test ./DatabasesForDevelopers.Tests/DatabasesForDevelopers.Tests.csproj --filter "FullyQualifiedName~DelayedRefreshAndCheckout" --logger "console;verbosity=detailed"
```

## Coverage

### PostgreSQL

- Highest eligible discount, no stacking, Danish weekend boundary, expiry and validity deadlines.
- Customer eligibility, version increments, invalid price and discount rollback, discount update and deletion.
- Checkout totals, duplicate items, historical prices and invalid order rejection.
- Transaction rollback, concurrent price updates and checkout waiting for a price update.

### Redis

- Delayed writes after a price update with TTL, invalidation and version checks.
- Cart and checkout prices for each caching strategy.
- Expiration of stale prices and rejection of expired pricing snapshots.
- Version markers surviving price expiration, invalidation of both customer categories and outdated invalidations.
- Concurrent cache writes retaining the highest version and failed PostgreSQL updates leaving Redis unchanged.

The cache consistency tests invoke the actual orders controller and use PostgreSQL to calculate checkout prices. They do not start an HTTP server or test authentication or payment processing.

## Results

All 30 tests passed in the [recorded run](../test-results.txt). See the [test report](../TEST_RESULTS.md) for the order of operations, comparison of the caching strategies and experimental results.
