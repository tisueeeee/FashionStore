namespace FashionStore.Options;

public class RefundOptions
{
    public const string SectionName = "Refunds";
    /// <summary>How many days after delivery a buyer may still ask for a refund.</summary>
    public int WindowDays { get; set; } = 7;
    public int MaxPhotos { get; set; } = 5;
}
