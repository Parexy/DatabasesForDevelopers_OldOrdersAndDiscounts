namespace DatabasesForDevelopers_OldOrdersAndDiscounts.DTOs;

public class CreateCartRequest
{
    public int ProductId { get; set; }
    public int Quantity { get; set; }
}