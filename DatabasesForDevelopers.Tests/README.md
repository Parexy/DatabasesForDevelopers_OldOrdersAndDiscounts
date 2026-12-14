# PostgreSQL integration tests

The tests run against a temporary PostgreSQL 17 container using Testcontainers. They apply the application's actual EF Core migrations and do not use the development database or the API.

## Run

Start Docker Desktop. From the repository root:

```powershell
dotnet sln .\DatabasesForDevelopers_OldOrdersAndDiscounts.slnx add .\DatabasesForDevelopers.Tests\DatabasesForDevelopers.Tests.csproj
dotnet test .\DatabasesForDevelopers.Tests\DatabasesForDevelopers.Tests.csproj
```

The solution-add command is only needed once. The test container uses a random port and is removed after the collection completes. No Docker Compose startup is required for these tests.

## Prerequisites

The application needs the `UpdatePricingRules` migration and the new `AddCheckoutAndDiscountFunctions` migration (or equivalent definitions of `update_discount`, `delete_discount`, and `create_order`). The latter was not present in the reviewed GitHub commit. Tests for these functions will fail with PostgreSQL SQLSTATE 42883 if they have not been implemented. Existing ShopDbContext pricing and price-update methods are used directly; the new functions are invoked through parameterized SQL to avoid depending on uncommitted C# wrappers.

Tests create their own products and customers. The PostgreSQL test collection runs sequentially except for explicit concurrent operations within tests. Fixed timestamps are used for weekend and expiry tests. A single container is shared for the test collection.

## Coverage

- Highest eligible discount, no stacking, Danish weekend boundary, expiry and validity deadlines.
- Customer eligibility, version increments, invalid price and discount rollback, discount update/disable/delete.
- Checkout totals, duplicate items, historical prices, invalid order rejection.
- Concurrent price updates and checkout waiting on a price update.

The Redis cache race, HTTP endpoints, authentication and payment processing are not covered by this project. The checkout tests exercise authoritative PostgreSQL pricing without Redis.
