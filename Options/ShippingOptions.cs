namespace FashionStore.Options;

/// <summary>Fixed shipping fee, charged once per vendor order (a cart with 2 vendors = 2 fees).</summary>
public class ShippingOptions
{
    public const string SectionName = "Shipping";
    public decimal FlatFeePerVendorOrder { get; set; } = 10.00m;
    public string Currency { get; set; } = "myr";
}
