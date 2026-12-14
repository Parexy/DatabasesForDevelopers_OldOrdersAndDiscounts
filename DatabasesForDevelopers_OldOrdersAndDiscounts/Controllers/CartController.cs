using Microsoft.AspNetCore.Mvc;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Services;
using DatabasesForDevelopers_OldOrdersAndDiscounts.DTOs;

namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Controllers;

[ApiController]
[Route("api/customers/{customerId}/cart")]
public class CartController : ControllerBase
{
    private readonly ShoppingCartService _cartService;

    public CartController(ShoppingCartService cartService)
    {
        _cartService = cartService;
    }

    // GET: api/customers/1/cart
    [HttpGet]
    public async Task<IActionResult> GetCart(int customerId)
    {
        var items = await _cartService.GetCartDetailsAsync(customerId);

        var total = items.Sum(i => i.FinalUnitPrice * i.Quantity);

        return Ok(new
        {
            CustomerId = customerId,
            Items = items,
            Total = total
        });
    }

    // POST: api/customers/1/cart/items
    [HttpPost("items")]
    public async Task<IActionResult> AddToCart(
        int customerId,
        [FromBody] CreateCartRequest request)
    {
        var success = await _cartService.AddToCartAsync(
            customerId,
            request.ProductId,
            request.Quantity);

        if (!success)
            return BadRequest("Invalid customer, product or quantity.");

        return Ok(new
        {
            Message = "Product added to cart."
        });
    }

    // PUT: api/customers/1/cart/items/1
    [HttpPut("items/{productId}")]
    public async Task<IActionResult> UpdateQuantity(
        int customerId,
        int productId,
        [FromBody] UpdateCartRequest request)
    {
        var success = await _cartService.UpdateQuantityAsync(
            customerId,
            productId,
            request.Quantity);

        if (!success)
            return NotFound("Product not found in cart or invalid quantity.");

        return Ok(new
        {
            Message = "Cart quantity updated."
        });
    }

    // DELETE: api/customers/1/cart/items/1
    [HttpDelete("items/{productId}")]
    public async Task<IActionResult> RemoveFromCart(
        int customerId,
        int productId)
    {
        var success = await _cartService.RemoveFromCartAsync(
            customerId,
            productId);

        if (!success)
            return NotFound("Product not found in cart.");

        return NoContent();
    }

    // DELETE: api/customers/1/cart
    [HttpDelete]
    public async Task<IActionResult> ClearCart(int customerId)
    {
        await _cartService.ClearCartAsync(customerId);

        return NoContent();
    }
}