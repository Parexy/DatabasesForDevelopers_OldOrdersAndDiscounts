# PostgreSQL and Redis integration tests

We use Testcontainers to test the application against PostgreSQL 17 and Redis 7. The tests start their own containers, apply the EF Core migrations and create their own test data. This means we can run the tests independently of the development database and the running application.

## Run

Install the .NET 10 SDK and start Docker Desktop with Linux containers. Run the tests from the repository root.

```powershell
dotnet test ./DatabasesForDevelopers.Tests/DatabasesForDevelopers.Tests.csproj
```

The test project is included in the solution. Testcontainers assigns the ports and removes the containers when the test collections finish. Docker Compose and manual database migrations are therefore unnecessary.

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

For the cache consistency tests, we create an order through the orders controller and let PostgreSQL calculate the price. The tests call the controller directly. HTTP requests, authentication and payment processing are outside the scope of these tests.

## Results

All 30 tests passed when we ran the [full test suite](../test-results.txt). The [test report](../TEST_RESULTS.md) contains our comparison of the three cache strategies and the results from the other consistency tests.
