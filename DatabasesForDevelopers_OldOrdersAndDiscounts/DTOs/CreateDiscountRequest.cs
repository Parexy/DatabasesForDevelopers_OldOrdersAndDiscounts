namespace DatabasesForDevelopers_OldOrdersAndDiscounts.DTOs;

public class CreateDiscountRequest
{
    public decimal Percentage { get; set; }
    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }
    public bool RequiresStudent { get; set; }
    public bool WeekendOnly { get; set; }
}
