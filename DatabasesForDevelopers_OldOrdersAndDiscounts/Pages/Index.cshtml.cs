using DatabasesForDevelopers_OldOrdersAndDiscounts.Data;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Pages;

public class IndexModel : PageModel
{
    private readonly ShopDbContext _context;

    public IndexModel(ShopDbContext context)
    {
        _context = context;
    }

    public IReadOnlyList<ProductCard> Products { get; private set; } = [];

    public async Task OnGetAsync()
    {
        Products = await _context.Products
            .AsNoTracking()
            .OrderBy(p => p.Id)
            .Select(p => new ProductCard(
                p.Id,
                p.Name,
                p.BasePrice
            ))
            .ToListAsync();
    }

    public sealed record ProductCard(
        int ProductId,
        string Name,
        decimal BasePrice
    );
}