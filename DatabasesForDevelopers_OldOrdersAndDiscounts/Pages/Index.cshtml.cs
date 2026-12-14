using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Pages;

public class IndexModel : PageModel
{
    public IReadOnlyList<ProductCard> Products { get; } =
    [
        new(1, "Computer", 8999.00m),
        new(2, "Book", 249.00m),
        new(3, "Headphones", 799.00m),
        new(4, "Keyboard", 499.00m),
        new(5, "Mouse", 299.00m)
    ];

    public void OnGet()
    {
    }

    public sealed record ProductCard(
        int ProductId,
        string Name,
        decimal BasePrice
    );
}