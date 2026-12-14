# DatabasesForDevelopers_OldOrdersAndDiscounts

A small shop application built with ASP.NET Core, PostgreSQL and Redis. PostgreSQL handles product prices, discounts and historical orders, while Redis is used for shopping carts and cached product pricing. Only the highest eligible discount is applied to each product.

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

The shopping cart is available through the shop page and Swagger. Order creation through the API is currently not connected to the PostgreSQL checkout function and returns HTTP 501.

## 6. Run the tests

```powershell
dotnet test ./DatabasesForDevelopers.Tests/DatabasesForDevelopers.Tests.csproj
```

The integration tests use Testcontainers to start a separate PostgreSQL 17 database and apply the migrations automatically. They test discount eligibility, pricing versions, checkout, historical prices and concurrency. Docker Desktop must be running, but the development containers do not need to be running for the tests.