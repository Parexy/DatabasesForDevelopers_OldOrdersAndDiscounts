# Test results — An old price in a new cache entry

We ran 30 integration tests in total, 19 for PostgreSQL and 11 for Redis. [All 30 tests passed](https://github.com/Parexy/DatabasesForDevelopers_OldOrdersAndDiscounts/blob/9e9ec4dc2a4fd98834a7a92a6326f51a967490e4/test-results.txt#L110-L113) in 38.32 seconds. The full output from our test run can be found in [test-results.txt](test-results.txt).

## Delayed refresh and checkout

We use [DelayedRefreshAndCheckout](DatabasesForDevelopers.Tests/Redis/CacheConsistencyTests.cs) to simulate a background job that reads a price and finishes after the price has been updated. To compare the three strategies, we run the same test using the following order of operations.

1. Read a product priced at 100 (version 1) from PostgreSQL and cache it in Redis.
2. Update the price to 150 (version 2) through the discount service.
3. Attempt to write the old price with version 1 back to Redis and check the value in the cache.
4. Add one product to a regular customer's cart, check the price shown in the cart and create an order through the orders controller.

| Strategy | Delayed write | Redis immediately after write | Cart | Saved order |
| --- | --- | --- | ---: | ---: |
| [`TtlOnly`](https://github.com/Parexy/DatabasesForDevelopers_OldOrdersAndDiscounts/blob/9e9ec4dc2a4fd98834a7a92a6326f51a967490e4/test-results.txt#L31-L40) | Accepted | 100 (v1) | 100 | 150 (v2) |
| [`Invalidation`](https://github.com/Parexy/DatabasesForDevelopers_OldOrdersAndDiscounts/blob/9e9ec4dc2a4fd98834a7a92a6326f51a967490e4/test-results.txt#L45-L54) | Accepted | 100 (v1) | 100 | 150 (v2) |
| [`VersionCheck`](https://github.com/Parexy/DatabasesForDevelopers_OldOrdersAndDiscounts/blob/9e9ec4dc2a4fd98834a7a92a6326f51a967490e4/test-results.txt#L17-L26) | Rejected | Empty | 150 | 150 (v2) |

All three cases passed because the assertions check the expected behavior of each strategy, including when an outdated write is accepted.

With invalidation, the old price was removed in step 2. However, the background job was still able to write it back in step 3. With version checking, Redis had already stored version 2 in a separate key and could reject the write with version 1. The next request from the cart then fetched the updated price from PostgreSQL.

Checkout used version 2 and cleared the cart in all three cases. With TTL and invalidation there was still a difference of 50 between the price shown in the cart and the final order total. In an actual shop, it would make sense to inform the customer of the new price and ask them to confirm it before creating the order. We have limited this test to checking which price is stored on the order.

## Cache expiration

We also wanted to see how long the old price would stay in Redis when using TTL. In [TtlOnlyEventuallyRefreshesStalePrice](DatabasesForDevelopers.Tests/Redis/CacheEdgeCaseTests.cs), writing the old price back gave it a new TTL of 30 seconds. Before expiration, the cached price was 100 (v1). After expiration, the next request fetched 150 (v2) from PostgreSQL and cached it again.

The time measured from the delayed write until the price was fetched again was [30.07 seconds](https://github.com/Parexy/DatabasesForDevelopers_OldOrdersAndDiscounts/blob/9e9ec4dc2a4fd98834a7a92a6326f51a967490e4/test-results.txt#L92-L95). We checked whether the key had expired every 100 ms, so the measurement also includes the polling interval and the time it took to retrieve the price. This shows how the old price can stay in the cache for another 30 seconds even if the price was already updated in PostgreSQL.

## Other consistency tests

We also tested a few situations that can affect the consistency of the cache.

| Scenario | Result |
| --- | --- |
| A 25% discount expired without a version change | The cache rejected the expired price of 75 and kept 100. Checking the version alone would have missed this change. |
| The price key expired before an old job finished | The key containing version 2 still existed after the price key expired, so the write with version 1 was rejected. |
| A product had both regular and student prices | Invalidation and version checking removed both entries on update. |
| Versions 2 and 3 were written concurrently | Both writes succeeded in our test run, and the final cached price was 200 (v3). A subsequent write with version 2 was rejected. The order of the concurrent writes can vary. |
| Late v2 and duplicate v3 invalidations arrived | The cached price remained 200 (v3). |
| PostgreSQL rejected a negative price | The database and Redis stayed at version 1 with a price of 100. |

## Checkout and order history

We also tested what happens when checkout takes place during a price update. In the [concurrency tests](https://github.com/Parexy/DatabasesForDevelopers_OldOrdersAndDiscounts/blob/9e9ec4dc2a4fd98834a7a92a6326f51a967490e4/test-results.txt#L90-L91), checkout had to wait for the price update to commit before it could use the updated price. This can delay checkout when an update is already in progress, but it ensures that checkout in this situation uses the newly committed price.

In the [rollback tests](https://github.com/Parexy/DatabasesForDevelopers_OldOrdersAndDiscounts/blob/9e9ec4dc2a4fd98834a7a92a6326f51a967490e4/test-results.txt#L29-L30), we also tested a failure after the order header was inserted. The transaction was rolled back and no partial order was left in the database.

To test whether prices from previous orders were preserved, we created an [order](DatabasesForDevelopers.Tests/PostgreSQL/CheckoutTests.cs) for a student with two keyboards priced at 500 each and a mouse priced at 300. A student discount of 25% reduced the keyboard price to 375. We then updated the keyboard's base price to 800, which resulted in a new student price of 600. The previous order still had the original price of 375 per keyboard and a total of 1,050.

## Reproduce the results

With Docker Desktop running and the .NET 10 SDK installed, run these commands from the repository root in PowerShell. The first saves the full console output to a separate file so the recorded run is preserved. The second runs only the three delayed refresh cases.

```powershell
dotnet test ./DatabasesForDevelopers.Tests/DatabasesForDevelopers.Tests.csproj --logger "console;verbosity=detailed" | Tee-Object -FilePath test-results-local.txt

dotnet test ./DatabasesForDevelopers.Tests/DatabasesForDevelopers.Tests.csproj --filter "FullyQualifiedName~DelayedRefreshAndCheckout" --logger "console;verbosity=detailed"
```

## Conclusion

Based on our results, TTL limits how long a cached price can remain outdated after a write, and invalidation removes existing cache entries when a price is updated. Both strategies still allow an old price to be written back by a delayed job. Version checking prevents the old write as long as Redis knows the newer version. We therefore chose version checking for the application, along with checking the validity period of the cached price because discount expiry can change a price without changing its version.

We use PostgreSQL as the source of truth at checkout because cache updates and database updates can fail independently. The tests show that checkout stores the current price for all three cache strategies, even when the cart displays an old price.

The order of operations is controlled in our tests so that the race condition can be reproduced. We have not measured how often it occurs in production, compared the performance of the three strategies or tested failures between a PostgreSQL update and Redis invalidation.

[Back to the README](README.md)
