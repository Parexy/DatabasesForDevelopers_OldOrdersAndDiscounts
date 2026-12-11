namespace DatabasesForDevelopers_OldOrdersAndDiscounts.Models;

public class Customer
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public bool IsStudent { get; set; }

    public ICollection<Order> Orders { get; set; } = [];
}