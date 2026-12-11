namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Models;

public class Discount
{
    public int Id { get; set; }

    public int ProductId { get; set; }

    public decimal Percentage { get; set; }

    public DateTime StartsAt { get; set; }

    public DateTime EndsAt { get; set; }

    public bool IsActive { get; set; } = true;

    public bool RequiresStudent { get; set; }

    public bool WeekendOnly { get; set; }

    public Product Product { get; set; } = null!;
}