using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Migrations
{
    public partial class UpdatePricingRules : Migration
    {

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
        DROP VIEW "ProductPricing";

        CREATE FUNCTION product_pricing_at(
            p_at TIMESTAMPTZ
        )
        RETURNS TABLE (
            "ProductId" INTEGER,
            "Name" TEXT,
            "BasePrice" NUMERIC,
            "DiscountPercentage" NUMERIC,
            "EffectivePrice" NUMERIC,
            "PricingVersion" INTEGER,
            "CalculatedAt" TIMESTAMPTZ,
            "NextPricingChange" TIMESTAMPTZ,
            "ValidUntil" TIMESTAMPTZ,
            "ForStudent" BOOLEAN
        )
        LANGUAGE SQL
        STABLE
        AS $$
            WITH clock AS (
                SELECT
                    p_at AS now_utc,

                    EXTRACT(ISODOW FROM
                        p_at AT TIME ZONE 'Europe/Copenhagen'
                    ) IN (6, 7) AS is_weekend,

                    (
                        (
                            p_at AT TIME ZONE 'Europe/Copenhagen'
                        )::date + 1
                    )::timestamp
                    AT TIME ZONE 'Europe/Copenhagen'
                        AS next_midnight
            )

            SELECT
                p."Id",
                p."Name"::TEXT,
                p."BasePrice",

                COALESCE(d.percentage, 0),

                ROUND(
                    p."BasePrice" *
                    (1 - COALESCE(d.percentage, 0) / 100),
                    2
                ),

                p."PricingVersion",

                clock.now_utc,

                d.next_change,

                LEAST(
                    clock.now_utc + INTERVAL '30 seconds',
                    d.next_change
                ),

                customer.for_student

            FROM "Products" p

            CROSS JOIN (
                VALUES (FALSE), (TRUE)
            ) AS customer(for_student)

            CROSS JOIN clock

            LEFT JOIN LATERAL (
                SELECT
                    MAX(discount."Percentage") FILTER (
                        WHERE
                            discount."StartsAt" <= clock.now_utc
                            AND discount."EndsAt" > clock.now_utc
                            AND (
                                NOT discount."WeekendOnly"
                                OR clock.is_weekend
                            )
                    ) AS percentage,

                    LEAST(
                        MIN(
                            CASE
                                WHEN discount."StartsAt" > clock.now_utc
                                    THEN discount."StartsAt"
                                WHEN discount."EndsAt" > clock.now_utc
                                    THEN discount."EndsAt"
                            END
                        ),
                        MIN(
                            CASE
                                WHEN discount."WeekendOnly"
                                    THEN clock.next_midnight
                            END
                        )
                    ) AS next_change

                FROM "Discounts" discount

                WHERE discount."ProductId" = p."Id"
                    AND discount."IsActive"
                    AND discount."EndsAt" > clock.now_utc
                    AND (
                        NOT discount."RequiresStudent"
                        OR customer.for_student
                    )
            ) d ON TRUE;
        $$;

        CREATE VIEW "ProductPricing" AS
        SELECT *
        FROM product_pricing_at(STATEMENT_TIMESTAMP());
        """);

            migrationBuilder.Sql("""
        CREATE FUNCTION create_discount(
            p_product_id INTEGER,
            p_percentage NUMERIC,
            p_starts_at TIMESTAMPTZ,
            p_ends_at TIMESTAMPTZ,
            p_requires_student BOOLEAN,
            p_weekend_only BOOLEAN
        )
        RETURNS INTEGER
        LANGUAGE plpgsql
        AS $$
        DECLARE
            new_version INTEGER;
        BEGIN
            UPDATE "Products"
            SET "PricingVersion" = "PricingVersion" + 1
            WHERE "Id" = p_product_id
            RETURNING "PricingVersion" INTO new_version;

            IF NOT FOUND THEN
                RAISE EXCEPTION 'Product does not exist';
            END IF;

            INSERT INTO "Discounts" (
                "ProductId",
                "Percentage",
                "StartsAt",
                "EndsAt",
                "IsActive",
                "RequiresStudent",
                "WeekendOnly"
            )
            VALUES (
                p_product_id,
                p_percentage,
                p_starts_at,
                p_ends_at,
                TRUE,
                p_requires_student,
                p_weekend_only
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
            TIMESTAMPTZ,
            BOOLEAN,
            BOOLEAN
        );

        DROP VIEW "ProductPricing";

        DROP FUNCTION product_pricing_at(TIMESTAMPTZ);

        CREATE VIEW "ProductPricing" AS
        SELECT
            p."Id" AS "ProductId",
            p."Name",
            p."BasePrice",

            COALESCE(d.percentage, 0)
                AS "DiscountPercentage",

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
        }

    }
}
