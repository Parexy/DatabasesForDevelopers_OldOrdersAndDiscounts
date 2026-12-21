# Test results — An old price in a new cache entry

**[30 of 30 tests passed](https://github.com/Parexy/DatabasesForDevelopers_OldOrdersAndDiscounts/blob/9e9ec4dc2a4fd98834a7a92a6326f51a967490e4/test-results.txt#L110-L113) in 38.3199 seconds.** The [full console output](test-results.txt) covers 19 PostgreSQL tests and 11 Redis integration tests. The links below point to the recorded run so the evidence stays available if the log is replaced.

## Delayed refresh and checkout

[DelayedRefreshAndCheckout](DatabasesForDevelopers.Tests/Redis/CacheConsistencyTests.cs) simulates a slow background job by holding on to the original price and writing it back after the update. Each strategy follows the same sequence.

1. Read a product priced at 100 (version 1) from PostgreSQL and cache it in Redis.
2. Update the price to 150 (version 2) through the discount service.
3. Try to write the saved version 1 back to Redis and inspect the key immediately.
4. Add one unit to a regular customer’s cart, read the cart price and create the order through the orders controller.

| Strategy | Delayed write | Redis immediately after write | Cart | Saved order |
| --- | --- | --- | ---: | ---: |
| [`TtlOnly`](https://github.com/Parexy/DatabasesForDevelopers_OldOrdersAndDiscounts/blob/9e9ec4dc2a4fd98834a7a92a6326f51a967490e4/test-results.txt#L31-L40) | Accepted | 100 (v1) | 100 | 150 (v2) |
| [`Invalidation`](https://github.com/Parexy/DatabasesForDevelopers_OldOrdersAndDiscounts/blob/9e9ec4dc2a4fd98834a7a92a6326f51a967490e4/test-results.txt#L45-L54) | Accepted | 100 (v1) | 100 | 150 (v2) |
| [`VersionCheck`](https://github.com/Parexy/DatabasesForDevelopers_OldOrdersAndDiscounts/blob/9e9ec4dc2a4fd98834a7a92a6326f51a967490e4/test-results.txt#L17-L26) | Rejected | Empty | 150 | 150 (v2) |

All three cases passed because the test checks whether each strategy behaves as predicted. Invalidation removed the old entry in step 2, but the delayed write recreated it in step 3. Version checking kept a separate record of version 2. That blocked the write and left the price key empty until the cart requested the current price from PostgreSQL.

Checkout saved version 2 and cleared the cart in every case. The first two strategies still left a **50-unit difference** between the displayed price and the order total. A shop could ask the customer to confirm a changed total before placing the order. This experiment checks order creation, without a confirmation step.

## How long did the old price stay visible?

In [TtlOnlyEventuallyRefreshesStalePrice](DatabasesForDevelopers.Tests/Redis/CacheEdgeCaseTests.cs), the delayed write gave the old price a fresh **30.00-second** time to live. A read before expiry returned 100 (v1). After the key expired, the next read fetched 150 (v2) from PostgreSQL and cached it. The test recorded **[30.07 seconds](https://github.com/Parexy/DatabasesForDevelopers_OldOrdersAndDiscounts/blob/9e9ec4dc2a4fd98834a7a92a6326f51a967490e4/test-results.txt#L92-L95)** from the delayed write through that read. It checked the key every 100 ms, so the elapsed time includes polling and the reload.

## Other consistency checks

| Scenario | Result |
| --- | --- |
| A 25% discount expired without a version change | The cache rejected the expired price of 75 and kept 100. Checking the version alone would have missed this change. |
| The price key expired before an old job finished | The version 2 marker survived without a TTL and blocked version 1. |
| A product had both regular and student prices | Invalidation and version checking removed both entries on update. |
| Versions 2 and 3 were written concurrently | Both writes succeeded in this run. The final price was 200 (v3). A later v2 write failed. The order of concurrent writes can vary. |
| Late v2 and duplicate v3 invalidations arrived | The cached price remained 200 (v3). |
| PostgreSQL rejected a negative price | The database and Redis stayed at version 1 with a price of 100. |

## Checkout and order history

In the [concurrency tests](https://github.com/Parexy/DatabasesForDevelopers_OldOrdersAndDiscounts/blob/9e9ec4dc2a4fd98834a7a92a6326f51a967490e4/test-results.txt#L90-L91), checkout waited for a pending price update and used the committed price. Waiting can delay checkout, but it prevents the order from using the price that existed before that update. The [rollback tests](https://github.com/Parexy/DatabasesForDevelopers_OldOrdersAndDiscounts/blob/9e9ec4dc2a4fd98834a7a92a6326f51a967490e4/test-results.txt#L29-L30) also covered a failure after the order header had been inserted. No partial order remained.

The [checkout tests](DatabasesForDevelopers.Tests/PostgreSQL/CheckoutTests.cs) also checked what happens to an existing order. A student bought two keyboards at 375 each after a 25% discount on 500, plus a mouse at 300. When the keyboard base price rose to 800, the current student price became 600. The saved order still showed 375 per keyboard and a total of **1,050**.

## Reproduce the results

With Docker Desktop running and the .NET 10 SDK installed, run these commands from the repository root in PowerShell. The first saves the full console output to a separate file so the recorded run is preserved. The second runs only the three delayed refresh cases.

```powershell
dotnet test ./DatabasesForDevelopers.Tests/DatabasesForDevelopers.Tests.csproj --logger "console;verbosity=detailed" | Tee-Object -FilePath test-results-local.txt

dotnet test ./DatabasesForDevelopers.Tests/DatabasesForDevelopers.Tests.csproj --filter "FullyQualifiedName~DelayedRefreshAndCheckout" --logger "console;verbosity=detailed"
```

The tests control the order of the delayed write. They show which strategies allow the stale price under these conditions. They do not measure how frequently this happens in production or compare throughput.

[Back to the README](README.md)
