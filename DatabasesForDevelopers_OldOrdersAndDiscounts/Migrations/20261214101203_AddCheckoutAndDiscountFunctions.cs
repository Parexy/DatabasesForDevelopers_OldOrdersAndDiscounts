using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Migrations
{
    public partial class AddCheckoutAndDiscountFunctions : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
            CREATE FUNCTION update_discount(
                p_product_id INTEGER,
                p_discount_id INTEGER,
                p_percentage NUMERIC,
                p_starts_at TIMESTAMPTZ,
                p_ends_at TIMESTAMPTZ,
                p_requires_student BOOLEAN,
                p_weekend_only BOOLEAN,
                p_is_active BOOLEAN
            )
            RETURNS INTEGER
            LANGUAGE plpgsql
            AS $$
            DECLARE
                new_version INTEGER;
            BEGIN
                -- Lock the product before modifying its pricing rules.
                PERFORM 1
                FROM "Products"
                WHERE "Id" = p_product_id
                FOR UPDATE;

                IF NOT FOUND THEN
                    RETURN NULL;
                END IF;

                UPDATE "Discounts"
                SET
                    "Percentage" = p_percentage,
                    "StartsAt" = p_starts_at,
                    "EndsAt" = p_ends_at,
                    "RequiresStudent" = p_requires_student,
                    "WeekendOnly" = p_weekend_only,
                    "IsActive" = p_is_active
                WHERE "Id" = p_discount_id
                    AND "ProductId" = p_product_id;

                IF NOT FOUND THEN
                    RETURN NULL;
                END IF;

                UPDATE "Products"
                SET "PricingVersion" = "PricingVersion" + 1
                WHERE "Id" = p_product_id
                RETURNING "PricingVersion" INTO new_version;

                RETURN new_version;
            END;
            $$;
            """);

            migrationBuilder.Sql("""
            CREATE FUNCTION delete_discount(
                p_product_id INTEGER,
                p_discount_id INTEGER
            )
            RETURNS INTEGER
            LANGUAGE plpgsql
            AS $$
            DECLARE
                new_version INTEGER;
            BEGIN
                PERFORM 1
                FROM "Products"
                WHERE "Id" = p_product_id
                FOR UPDATE;

                IF NOT FOUND THEN
                    RETURN NULL;
                END IF;

                DELETE FROM "Discounts"
                WHERE "Id" = p_discount_id
                    AND "ProductId" = p_product_id;

                IF NOT FOUND THEN
                    RETURN NULL;
                END IF;

                UPDATE "Products"
                SET "PricingVersion" = "PricingVersion" + 1
                WHERE "Id" = p_product_id
                RETURNING "PricingVersion" INTO new_version;

                RETURN new_version;
            END;
            $$;
            """);

            migrationBuilder.Sql("""
            CREATE FUNCTION create_order(
                p_customer_id INTEGER,
                p_product_ids INTEGER[],
                p_quantities INTEGER[]
            )
            RETURNS INTEGER
            LANGUAGE plpgsql
            VOLATILE
            AS $$
            DECLARE
                v_order_id INTEGER;
                v_customer_name TEXT;
                v_is_student BOOLEAN;
                v_created_at TIMESTAMPTZ;
                v_total NUMERIC;
                v_locked_count INTEGER;
                v_inserted_count INTEGER;
            BEGIN
                -- Validate the order input.
                IF p_product_ids IS NULL
                    OR p_quantities IS NULL
                    OR cardinality(p_product_ids) = 0
                    OR array_ndims(p_product_ids) <> 1
                    OR array_ndims(p_quantities) <> 1
                    OR cardinality(p_product_ids)
                        <> cardinality(p_quantities)
                THEN
                    RAISE EXCEPTION 'Invalid order items';
                END IF;

                IF EXISTS (
                    SELECT 1
                    FROM unnest(
                        p_product_ids,
                        p_quantities
                    ) AS item(product_id, quantity)
                    WHERE item.product_id IS NULL
                        OR item.quantity IS NULL
                        OR item.product_id <= 0
                        OR item.quantity <= 0
                ) THEN
                    RAISE EXCEPTION 'Invalid product ID or quantity';
                END IF;

                -- Retrieve and lock the customer.
                SELECT
                    c."Name",
                    c."IsStudent"
                INTO
                    v_customer_name,
                    v_is_student
                FROM "Customers" c
                WHERE c."Id" = p_customer_id
                FOR SHARE;

                IF NOT FOUND THEN
                    RAISE EXCEPTION 'Customer does not exist';
                END IF;

                -- Lock the requested products in a consistent order.
                PERFORM p."Id"
                FROM "Products" p
                WHERE p."Id" = ANY(p_product_ids)
                ORDER BY p."Id"
                FOR SHARE;

                GET DIAGNOSTICS v_locked_count = ROW_COUNT;

                IF v_locked_count <> (
                    SELECT COUNT(DISTINCT product_id)
                    FROM unnest(p_product_ids) AS ids(product_id)
                ) THEN
                    RAISE EXCEPTION 'One or more products do not exist';
                END IF;

                -- Use one pricing timestamp for the entire order.
                v_created_at := CLOCK_TIMESTAMP();

                INSERT INTO "Orders" (
                    "CustomerId",
                    "CustomerName",
                    "WasStudent",
                    "CreatedAt",
                    "TotalPrice"
                )
                VALUES (
                    p_customer_id,
                    v_customer_name,
                    v_is_student,
                    v_created_at,
                    0
                )
                RETURNING "Id" INTO v_order_id;

                -- Calculate and persist authoritative purchase prices.
                WITH requested_items AS (
                    SELECT
                        item.product_id,
                        SUM(item.quantity)::INTEGER AS quantity
                    FROM unnest(
                        p_product_ids,
                        p_quantities
                    ) AS item(product_id, quantity)
                    GROUP BY item.product_id
                )
                INSERT INTO "OrderItems" (
                    "OrderId",
                    "ProductId",
                    "ProductName",
                    "Quantity",
                    "BaseUnitPrice",
                    "DiscountPercentage",
                    "FinalUnitPrice",
                    "PricingVersion"
                )
                SELECT
                    v_order_id,
                    pricing."ProductId",
                    pricing."Name",
                    item.quantity,
                    pricing."BasePrice",
                    pricing."DiscountPercentage",
                    pricing."EffectivePrice",
                    pricing."PricingVersion"
                FROM requested_items item
                JOIN product_pricing_at(v_created_at) pricing
                    ON pricing."ProductId" = item.product_id
                WHERE pricing."ForStudent" = v_is_student;

                GET DIAGNOSTICS v_inserted_count = ROW_COUNT;

                IF v_inserted_count <> v_locked_count THEN
                    RAISE EXCEPTION 'Could not calculate all prices';
                END IF;

                -- Calculate the total from the persisted order items.
                SELECT SUM(
                    "FinalUnitPrice" * "Quantity"
                )
                INTO v_total
                FROM "OrderItems"
                WHERE "OrderId" = v_order_id;

                UPDATE "Orders"
                SET "TotalPrice" = v_total
                WHERE "Id" = v_order_id;

                RETURN v_order_id;
            END;
            $$;
            """);

        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
        DROP FUNCTION IF EXISTS create_order(
            INTEGER,
            INTEGER[],
            INTEGER[]
        );

        DROP FUNCTION IF EXISTS delete_discount(
            INTEGER,
            INTEGER
        );

        DROP FUNCTION IF EXISTS update_discount(
            INTEGER,
            INTEGER,
            NUMERIC,
            TIMESTAMPTZ,
            TIMESTAMPTZ,
            BOOLEAN,
            BOOLEAN,
            BOOLEAN
        );
        """);
        }
    }
}
