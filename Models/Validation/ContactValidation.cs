using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace FashionStore.Models.Validation;

/// <summary>
/// A phone number that could really ring. Empty is allowed (combine with [Required] when it is compulsory).
///  - Malaysian numbers: mobile 01x-xxxxxxx(x) or landline 0x-xxxxxxxx, also written with +60 / 60.
///  - Other countries: start with + and the country code, 8-15 digits in total.
///  - Spaces and dashes are fine; letters are not; "11111111111" and other one-digit numbers are rejected.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public class ContactNumberAttribute : ValidationAttribute
{
    private const string Hint = "Please enter a valid phone number, e.g. 012-3456789 (Malaysia) or +65 9123 4567 (other countries).";

    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        var text = (value as string)?.Trim();
        if (string.IsNullOrEmpty(text)) return ValidationResult.Success;

        if (!Regex.IsMatch(text, @"^\+?[0-9][0-9 \-]*$")) return new ValidationResult(Hint);

        var digits = new string(text.Where(char.IsDigit).ToArray());
        if (digits.Distinct().Count() == 1) return new ValidationResult("That phone number does not look real. " + Hint);

        bool valid;
        if (text.StartsWith('+') && !digits.StartsWith("60"))
        {
            valid = digits.Length is >= 8 and <= 15;                       // international
        }
        else
        {
            var local = digits.StartsWith("60") ? "0" + digits[2..] : digits; // +60 12... -> 012...
            valid = Regex.IsMatch(local, @"^01[0-9]\d{7,8}$")               // mobile
                    || Regex.IsMatch(local, @"^0[3-9]\d{7,8}$");            // landline
        }
        return valid ? ValidationResult.Success : new ValidationResult(Hint);
    }
}

/// <summary>
/// A delivery address a courier can use: long enough, mostly real words, and with a 5-digit postcode
/// (Malaysian style, e.g. "47100 Puchong, Selangor"). Empty is allowed (combine with [Required]).
/// To accept addresses without a postcode, delete the last check.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public class ShippingAddressAttribute : ValidationAttribute
{
    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        var text = (value as string)?.Trim();
        if (string.IsNullOrEmpty(text)) return ValidationResult.Success;

        if (text.Length < 15 || text.Count(char.IsLetter) < 8)
            return new ValidationResult("Please enter your full address: house / street, area, city and state.");

        if (!Regex.IsMatch(text, @"(?<!\d)\d{5}(?!\d)"))
            return new ValidationResult("Please include your 5-digit postcode, e.g. 47100 Puchong, Selangor.");

        return ValidationResult.Success;
    }
}
