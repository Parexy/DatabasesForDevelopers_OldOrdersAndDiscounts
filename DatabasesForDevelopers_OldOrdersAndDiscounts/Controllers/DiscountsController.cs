using Microsoft.AspNetCore.Mvc;
using DatabasesForDevelopers_OldOrdersAndDiscounts.DTOs;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Services;

namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Controllers;

[ApiController]
[Route("api/products/{productId}/discounts")]
public class DiscountsController : ControllerBase
{
    private readonly DiscountService _discountService;

    public DiscountsController(DiscountService discountService)
    {
        _discountService = discountService;
    }

    // GET: api/products/{productId}/discounts
    [HttpGet]
    public async Task<IActionResult> GetDiscounts(int productId)
    {
        var discounts = await _discountService.GetDiscountsAsync(productId);

        return Ok(discounts);
    }

    // GET: api/products/{productId}/discounts/{discountId}
    [HttpGet("{discountId}")]
    public async Task<IActionResult> GetDiscount(
        int productId,
        int discountId)
    {
        var discount = await _discountService.GetDiscountAsync(
            productId,
            discountId);

        if (discount == null)
            return NotFound("Discount not found.");

        return Ok(discount);
    }

    // POST: api/products/{productId}/discounts
    [HttpPost]
    public async Task<IActionResult> CreateDiscount(
        int productId,
        [FromBody] CreateDiscountRequest request)
    {
        if (request.Percentage <= 0 || request.Percentage > 100)
            return BadRequest("Discount percentage must be between 0 and 100.");

        if (request.EndsAt <= request.StartsAt)
            return BadRequest("End date must be after start date.");

        int discountId = await _discountService.CreateDiscountAsync(
            productId,
            request.Percentage,
            request.StartsAt,
            request.EndsAt,
            request.RequiresStudent,
            request.WeekendOnly);

        var discount = await _discountService.GetDiscountAsync(
            productId,
            discountId);

        return CreatedAtAction(
            nameof(GetDiscount),
            new { productId, discountId },
            discount);
    }

    // PUT: api/products/{productId}/discounts/{discountId}
    [HttpPut("{discountId}")]
    public async Task<IActionResult> UpdateDiscount(
        int productId,
        int discountId,
        [FromBody] UpdateDiscountRequest request)
    {
        if (request.Percentage <= 0 || request.Percentage > 100)
            return BadRequest("Discount percentage must be between 0 and 100.");

        if (request.EndsAt <= request.StartsAt)
            return BadRequest("End date must be after start date.");

        int? result = await _discountService.UpdateDiscountAsync(
            productId,
            discountId,
            request.Percentage,
            request.StartsAt,
            request.EndsAt,
            request.RequiresStudent,
            request.WeekendOnly,
            request.IsActive);

        if (result == null)
            return NotFound("Discount not found.");

        var discount = await _discountService.GetDiscountAsync(
            productId,
            discountId);

        return Ok(discount);
    }

    // DELETE: api/products/{productId}/discounts/{discountId}
    [HttpDelete("{discountId}")]
    public async Task<IActionResult> DeleteDiscount(
        int productId,
        int discountId)
    {
        int? result = await _discountService.DeleteDiscountAsync(
            productId,
            discountId);

        if (result == null)
            return NotFound("Discount not found.");

        return NoContent();
    }
}