using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Data;
using DatabasesForDevelopers_OldOrdersAndDiscounts.DTOs;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Services;

namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Controllers;

[ApiController]
[Route("api/products")]
public class ProductsController : ControllerBase
{
    private readonly ShopDbContext _context;
    private readonly DiscountService _discountService;

    public ProductsController(
        ShopDbContext context,
        DiscountService discountService)
    {
        _context = context;
        _discountService = discountService;
    }

    // GET: api/products
    [HttpGet]
    public async Task<IActionResult> GetProducts()
    {
        var products = await _context.Products
            .AsNoTracking()
            .OrderBy(p => p.Id)
            .ToListAsync();

        return Ok(products);
    }

    // GET: api/products/4
    [HttpGet("{productId}")]
    public async Task<IActionResult> GetProduct(int productId)
    {
        var product = await _context.Products
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == productId);

        if (product == null)
            return NotFound("Product not found.");

        return Ok(product);
    }

    // GET: api/products/4/pricing/1
    [HttpGet("{productId}/pricing/{customerId}")]
    public async Task<IActionResult> GetPricing(
        int productId,
        int customerId)
    {
        var pricing = await _discountService
            .GetCustomerPricingAsync(productId, customerId);

        if (pricing == null)
            return NotFound("Product or customer not found.");

        return Ok(pricing);
    }

    // PUT: api/products/4/price
    [HttpPut("{productId}/price")]
    public async Task<IActionResult> UpdatePrice(
        int productId,
        [FromBody] UpdateProductPriceRequest request)
    {
        if (request.BasePrice < 0 ||
            request.BasePrice > 9999999999.99m)
            return BadRequest("Invalid product price.");

        if (decimal.Round(request.BasePrice, 2) != request.BasePrice)
            return BadRequest("Price cannot have more than two decimal places.");

        var pricingVersion = await _discountService
            .UpdateProductPriceAsync(
                productId,
                request.BasePrice);

        if (pricingVersion == null)
            return NotFound("Product not found.");

        return Ok(new
        {
            ProductId = productId,
            BasePrice = request.BasePrice,
            PricingVersion = pricingVersion.Value
        });
    }
}