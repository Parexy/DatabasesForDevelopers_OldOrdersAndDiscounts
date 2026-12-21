# DatabasesForDevelopers_OldOrdersAndDiscounts

For this project, we developed a small shop application using ASP.NET Core, PostgreSQL and Redis. PostgreSQL stores products, discounts, customers and orders. Redis is used for shopping carts and caching product prices.

A product can have multiple discounts, but only the highest discount the customer is eligible for is applied. The price and discount used at checkout are saved on the order so that changes to a product afterwards do not affect earlier orders.

## An old price in a new cache entry

We wanted to investigate what happens when a background job reads a product price before it is updated and writes the old price to Redis after the update has taken place. We implemented three cache strategies and tested them using the same order of operations.

| Strategy | Advantage | Disadvantage |
| --- | --- | --- |
| `TtlOnly` | Simple to implement, and cached prices expire automatically. | A delayed write can put the old price back in Redis with a new TTL of 30 seconds. |
| `Invalidation` | The cached prices for regular and student customers are removed after the price is updated. | A background job that already read the old price can recreate the deleted cache entry. |
| `VersionCheck` | A write is rejected if its pricing version is lower than the latest version known by Redis. | It requires a separate version key without a TTL and conditional transactions, which may have to be retried. |

We changed a product's price from 100 to 150 in the [test](TEST_RESULTS.md). With TTL and invalidation, the cart still showed 100 after the delayed write. With version checking, the old write was rejected and the cart showed 150. In all three cases, checkout used 150.

We chose to use version checking as the default strategy because it prevents an old price from being written back once Redis knows about the newer version. There is still a risk of stale data if the database update succeeds but the Redis invalidation fails, or if Redis loses the version key through eviction or a restart without durable storage.

For this reason, checkout uses PostgreSQL to calculate the current price and eligible discount. Only the product IDs and quantities are passed from the cart to PostgreSQL for pricing.

## Requirements

- .NET 10 SDK
- Docker Desktop running with Linux containers
- Git

Run the following commands from the repository root, where `docker-compose.yml` and the solution file are located.

## 1. Clone the repository

```powershell
git clone https://github.com/Parexy/DatabasesForDevelopers_OldOrdersAndDiscounts.git
cd DatabasesForDevelopers_OldOrdersAndDiscounts
```

## 2. Start PostgreSQL and Redis

```powershell
docker compose up -d postgres redis
docker compose ps
```

| Service | Address |
| --- | --- |
| PostgreSQL | localhost:5432 |
| Redis | localhost:6379 |

The PostgreSQL database, username and password are all `shop`. The connection strings are already configured in `appsettings.json` for local development.

## 3. Initialize the database

Restore the project dependencies and the local EF Core tool, then apply the existing migrations:

```powershell
dotnet restore
dotnet tool restore --tool-manifest ./dotnet-tools.json
dotnet ef database update --project ./DatabasesForDevelopers_OldOrdersAndDiscounts
```

The migrations create the database tables, pricing view and PostgreSQL functions. There is no need to generate new migrations to initialize the project.

## 4. Add example data

The shop page currently uses product IDs 1–5 and customer ID 1. These are added manually when setting up a new development database.

```powershell
docker compose exec postgres psql -U shop -d shop
```

Run the following SQL inside `psql`:

```sql
\set ON_ERROR_STOP on
BEGIN;

INSERT INTO "Customers" ("Id", "Name", "IsStudent")
VALUES (1, 'Student Customer', TRUE),
       (2, 'Regular Customer', FALSE);

INSERT INTO "Products" ("Id", "Name", "BasePrice")
VALUES (1, 'Computer', 8999.00),
       (2, 'Book', 249.00),
       (3, 'Headphones', 799.00),
       (4, 'Keyboard', 499.00),
       (5, 'Mouse', 299.00);

SELECT setval(pg_get_serial_sequence('"Customers"', 'Id'), 2);
SELECT setval(pg_get_serial_sequence('"Products"', 'Id'), 5);

SELECT create_discount(4, 10, NOW(), NOW() + INTERVAL '30 days', FALSE, FALSE);
SELECT create_discount(4, 20, NOW(), NOW() + INTERVAL '30 days', FALSE, TRUE);
SELECT create_discount(4, 25, NOW(), NOW() + INTERVAL '30 days', TRUE, FALSE);

COMMIT;
\q
```

The keyboard now has a general discount of 10%, a weekend discount of 20% and a student discount of 25%. A student receives a discount of 25% because only the highest eligible discount is applied. The example discounts expire after 30 days.

## 5. Start the application

To run the entire application with Docker:

```powershell
docker compose up -d --build api
```
- Shop: http://localhost:5108/
- Swagger: http://localhost:5108/swagger/index.html

Use the shop page or Swagger to add items to the cart. `POST /api/Orders` creates an order from the customer’s cart and clears the cart after a successful checkout.

## 6. Run the tests

```powershell
dotnet test ./DatabasesForDevelopers.Tests/DatabasesForDevelopers.Tests.csproj
```

The integration tests use Testcontainers to start isolated PostgreSQL 17 and Redis 7 containers and apply the database migrations. Docker Desktop must be running.

We ran all 30 integration tests, and all of them passed. The [console output](test-results.txt) contains the results, and the [test report](TEST_RESULTS.md) goes through the experiments and our findings.
