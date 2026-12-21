# DatabasesForDevelopers_OldOrdersAndDiscounts

A small shop application built with ASP.NET Core, PostgreSQL and Redis. PostgreSQL handles product prices, discounts and historical orders, while Redis is used for shopping carts and cached product pricing. Only the highest eligible discount is applied to each product.

## Which price should checkout use?

**Checkout should use the current price and eligible discount from PostgreSQL.** In the [delayed refresh experiment](TEST_RESULTS.md), the price changed from 100 to 150 while a background job still held the old price. With expiry alone or invalidation, the cart showed 100 and checkout stored 150. With version checks, both showed 150.

The difference comes down to what Redis remembers after an update.

| Strategy | Benefit | Trade-off |
| --- | --- | --- |
| `TtlOnly` | Each entry expires automatically. | A late write gives the old price another 30 seconds. Repeated writes can extend the problem. |
| `Invalidation` | Updating the price removes both the regular and student entries immediately. | Deleting the entries cannot stop a job that already read the old price from putting it back. |
| `VersionCheck` | Redis keeps the latest known product version even after the price expires, so it can reject older writes. | Each product needs a version key without a TTL. Conditional Redis transactions add work and may need retries. |

The shop uses `VersionCheck` by default. Redis can only reject an older version once it knows about the newer one. If the PostgreSQL update succeeds but the Redis invalidation fails, or if Redis loses the version marker through eviction or a restart without durable storage, stale writes may still be accepted. Checkout therefore passes product IDs and quantities to PostgreSQL and saves the calculated prices on the order. Later price changes leave completed orders unchanged.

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

The current shop page uses product IDs 1–5 and customer ID 1. The migrations do not insert those records automatically. Run this step once on a fresh development database to make the shopping cart usable.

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

The keyboard now has a general discount of 10%, a weekend discount of 20% and a student discount of 25%. A student receives 25%, not all three discounts combined. The example discounts expire after 30 days.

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

All 30 tests passed in the [recorded run](test-results.txt). The [test report](TEST_RESULTS.md) explains the results and shows how to reproduce the experiment.
