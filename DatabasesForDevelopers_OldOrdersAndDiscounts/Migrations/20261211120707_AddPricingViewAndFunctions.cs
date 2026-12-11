
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Migrations;

public partial class AddPricingViewAndFunctions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // View for calculating current product prices
        migrationBuilder.Sql("""
            CREATE OR REPLACE VIEW "ProductPricing" AS
            SELECT
                p."Id" AS "ProductId",
                p."Name",
                p."BasePrice",

                COALESCE(d.percentage, 0) AS "DiscountPercentage",

                ROUND(
                    p."BasePrice" *
                    (1 - COALESCE(d.percentage, 0) / 100),
                    2
                ) AS "EffectivePrice",

                p."PricingVersion",

                STATEMENT_TIMESTAMP() AS "CalculatedAt",

                d.next_change AS "NextPricingChange",

                LEAST(
                    STATEMENT_TIMESTAMP() + INTERVAL '30 seconds',
                    d.next_change
                ) AS "ValidUntil"

            FROM "Products" p

            LEFT JOIN LATERAL (
                SELECT
                    MAX("Percentage") FILTER (
                        WHERE "StartsAt" <= STATEMENT_TIMESTAMP()
                        AND "EndsAt" > STATEMENT_TIMESTAMP()
                    ) AS percentage,

                    MIN(
                        CASE
                            WHEN "StartsAt" > STATEMENT_TIMESTAMP()
                                THEN "StartsAt"
                            WHEN "EndsAt" > STATEMENT_TIMESTAMP()
                                THEN "EndsAt"
                        END
                    ) AS next_change

                FROM "Discounts"
                WHERE "ProductId" = p."Id"
                AND "IsActive" = TRUE
            ) d ON TRUE;
            """);

        // Update the base price and increment the pricing version
        migrationBuilder.Sql("""
            CREATE OR REPLACE FUNCTION update_product_price(
                product_id INTEGER,
                new_price NUMERIC
            )
            RETURNS INTEGER
            LANGUAGE SQL
            AS $$
                UPDATE "Products"
                SET
                    "BasePrice" = new_price,
                    "PricingVersion" = "PricingVersion" + 1
                WHERE "Id" = product_id
                RETURNING "PricingVersion";
            $$;
            """);

        // Create a discount and increment the pricing version
        migrationBuilder.Sql("""
            CREATE OR REPLACE FUNCTION create_discount(
                product_id INTEGER,
                percentage NUMERIC,
                starts_at TIMESTAMPTZ,
                ends_at TIMESTAMPTZ
            )
            RETURNS INTEGER
            LANGUAGE plpgsql
            AS $$
            DECLARE
                new_version INTEGER;
            BEGIN
                UPDATE "Products"
                SET "PricingVersion" = "PricingVersion" + 1
                WHERE "Id" = product_id
                RETURNING "PricingVersion" INTO new_version;

                IF NOT FOUND THEN
                    RAISE EXCEPTION 'Product does not exist';
                END IF;

                INSERT INTO "Discounts" (
                    "ProductId",
                    "Percentage",
                    "StartsAt",
                    "EndsAt",
                    "IsActive"
                )
                VALUES (
                    product_id,
                    percentage,
                    starts_at,
                    ends_at,
                    TRUE
                );

                RETURN new_version;
            END;
            $$;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP FUNCTION IF EXISTS create_discount(
                INTEGER,
                NUMERIC,
                TIMESTAMPTZ,
                TIMESTAMPTZ
            );

            DROP FUNCTION IF EXISTS update_product_price(
                INTEGER,
                NUMERIC
            );

            DROP VIEW IF EXISTS "ProductPricing";
            """);
    }
}
