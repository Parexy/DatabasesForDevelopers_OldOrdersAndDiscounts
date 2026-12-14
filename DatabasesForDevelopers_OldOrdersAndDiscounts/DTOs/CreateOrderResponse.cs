namespace DatabasesForDevelopers_OldOrdersAndDiscounts.DTOs;

public class CreateOrderResponse
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public bool WasStudent { get; set; }
    public DateTime CreatedAt { get; set; }
    public decimal TotalPrice { get; set; }

    public List<CreateOrderItemResponse> Items { get; set; } = [];
}

public class CreateOrderItemResponse
{
    public int ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal BaseUnitPrice { get; set; }
    public decimal DiscountPercentage { get; set; }
    public decimal FinalUnitPrice { get; set; }
    public int PricingVersion { get; set; }
}