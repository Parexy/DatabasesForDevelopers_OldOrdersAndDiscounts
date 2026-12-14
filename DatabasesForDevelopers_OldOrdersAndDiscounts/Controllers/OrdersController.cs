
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
    public async Task<IActionResult> CreateOrder([FromBody] CreateOrderRequest request)
    {
        var customer = await _context.Customers
            .FirstOrDefaultAsync(c => c.Id == request.CustomerId);

        if (customer == null)
            return NotFound("Customer not found.");

        var cart = await _cartService.GetCartAsync(customer.Id);

        if (cart.Count == 0)
            return BadRequest("Shopping cart is empty.");

        var cartItems = await _cartService.GetCartDetailsAsync(customer.Id);

        if (cartItems.Count != cart.Count)
            return BadRequest("One or more products could not be priced.");

        var order = new Order
        {
            CustomerId = customer.Id,
            CustomerName = customer.Name,
            WasStudent = customer.IsStudent,
            CreatedAt = DateTime.UtcNow,
            Items = cartItems.Select(item => new OrderItem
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

        order.TotalPrice = order.Items.Sum(
            item => item.FinalUnitPrice * item.Quantity
        );

        _context.Orders.Add(order);
        await _context.SaveChangesAsync();

        await _cartService.ClearCartAsync(customer.Id);

        return CreatedAtAction(
            nameof(GetOrder),
            new { id = order.Id },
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