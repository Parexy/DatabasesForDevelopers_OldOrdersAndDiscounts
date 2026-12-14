using System.ComponentModel.DataAnnotations;

namespace DatabasesForDevelopers_OldOrdersAndDiscounts.DTOs;

public class UpdateProductPriceRequest
{
    [Required]
    public decimal? RequestedPrice { get; set; }

    public decimal BasePrice => RequestedPrice!.Value;
}