
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

using DatabasesForDevelopers_OldOrdersAndDiscounts.Data;
using DatabasesForDevelopers_OldOrdersAndDiscounts.DTOs;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Models;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Services;

namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Controllers;

[ApiController]
[Route("api/[controller]")]
public class OrdersController : ControllerBase
{
    private readonly ShopDbContext _context;
    private readonly ShoppingCartService _cartService;

    public OrdersController(
        ShopDbContext context,
        ShoppingCartService cartService)
    {
        _context = context;
        _cartService = cartService;
    }

    // GET: api/Orders
    [HttpGet]
    public async Task<IActionResult> GetOrders()
    {
        var orders = await _context.Orders
            .Include(o => o.Items)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync();

        return Ok(orders.Select(MapOrder));
    }

    // GET: api/Orders/{id}
    [HttpGet("{id}")]
    public async Task<IActionResult> GetOrder(int id)
    {
        var order = await _context.Orders
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == id);

        if (order == null)
            return NotFound("Order not found.");

        return Ok(MapOrder(order));
    }

    // POST: api/Orders
    [HttpPost]
    public async Task<IActionResult> CreateOrder(
    [FromBody] CreateOrderRequest request)
    {
        var customerExists = await _context.Customers
            .AnyAsync(c => c.Id == request.CustomerId);

        if (!customerExists)
            return NotFound("Customer not found.");

        var cart = await _cartService.GetCartAsync(
            request.CustomerId);

        if (cart.Count == 0)
            return BadRequest("Shopping cart is empty.");

        var items = cart.Select(item =>
            new CreateOrderItemRequest
            {
                ProductId = item.Key,
                Quantity = item.Value
            }).ToList();

        var orderId = await _context.CreateOrderAsync(
            request.CustomerId,
            items);

        var order = await _context.GetOrderAsync(orderId);

        if (order == null)
            return Problem("Created order could not be retrieved.");

        await _cartService.ClearCartAsync(
            request.CustomerId);

        return CreatedAtAction(
            nameof(GetOrder),
            new { id = orderId },
            MapOrder(order)
        );
    }

    // DELETE: api/Orders/{id}
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteOrder(int id)
    {
        var order = await _context.Orders
            .FirstOrDefaultAsync(o => o.Id == id);

        if (order == null)
            return NotFound("Order not found.");

        _context.Orders.Remove(order);
        await _context.SaveChangesAsync();

        return NoContent();
    }

    private static CreateOrderResponse MapOrder(Order order)
    {
        return new CreateOrderResponse
        {
            Id = order.Id,
            CustomerId = order.CustomerId,
            CustomerName = order.CustomerName,
            WasStudent = order.WasStudent,
            CreatedAt = order.CreatedAt,
            TotalPrice = order.TotalPrice,
            Items = order.Items.Select(item => new CreateOrderItemResponse
            {
                ProductId = item.ProductId,
                ProductName = item.ProductName,
                Quantity = item.Quantity,
                BaseUnitPrice = item.BaseUnitPrice,
                DiscountPercentage = item.DiscountPercentage,
                FinalUnitPrice = item.FinalUnitPrice,
                PricingVersion = item.PricingVersion
            }).ToList()
        };
    }
}