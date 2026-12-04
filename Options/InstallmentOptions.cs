namespace FashionStore.Options;

/// <summary>Settings for 0% interest installment payment plans (e.g. 3-month or 6-month split pay).</summary>
public class InstallmentOptions
{
    public const string SectionName = "Installments";
    public bool Enabled { get; set; } = true;
    public decimal MinimumOrderAmount { get; set; } = 100.00m;
    public int[] SupportedMonths { get; set; } = [3, 6];
    public int IntervalDays { get; set; } = 30;
}
