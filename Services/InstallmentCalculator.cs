using FashionStore.Models.ViewModels;

namespace FashionStore.Services;

/// <summary>Splits an order total into equal 0%-interest installment lines whose sum exactly matches GrandTotal.</summary>
public static class InstallmentCalculator
{
    public static List<InstallmentScheduleLine> BuildSchedule(decimal totalAmount, int months, int intervalDays, DateTime startUtc)
    {
        if (months <= 1)
        {
            return new List<InstallmentScheduleLine>
            {
                new() { Number = 1, Amount = Pricing.Round(totalAmount), DueDateUtc = startUtc }
            };
        }

        // Work in cents to guarantee exact summation without rounding drift.
        var totalCents = (long)Math.Round(totalAmount * 100m, MidpointRounding.AwayFromZero);
        var baseCents = totalCents / months;
        var remainder = totalCents % months;

        var lines = new List<InstallmentScheduleLine>(months);
        for (var i = 0; i < months; i++)
        {
            // Place any leftover sen on the first installment so all subsequent payments are identical.
            var cents = baseCents + (i == 0 ? remainder : 0);
            lines.Add(new InstallmentScheduleLine
            {
                Number = i + 1,
                Amount = cents / 100m,
                DueDateUtc = startUtc.AddDays(intervalDays * i)
            });
        }
        return lines;
    }

    public static InstallmentOptionPreview BuildPreview(decimal totalAmount, int months, int intervalDays, DateTime startUtc)
    {
        var schedule = BuildSchedule(totalAmount, months, intervalDays, startUtc);
        return new InstallmentOptionPreview
        {
            Months = months,
            FirstInstallmentAmount = schedule[0].Amount,
            MonthlyAmount = schedule.Count > 1 ? schedule[1].Amount : schedule[0].Amount,
            Schedule = schedule
        };
    }
}
