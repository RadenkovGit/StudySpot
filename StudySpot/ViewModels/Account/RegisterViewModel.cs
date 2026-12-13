using System.ComponentModel.DataAnnotations;
using static StudySpot.Common.ValidationConstants;

namespace StudySpot.ViewModels.Account;

public class RegisterViewModel
{
    private string email = string.Empty;

    [Required]
    [EmailAddress]
    [StringLength(EmailMaxLength)]
    public string Email
    {
        get => email;
        set => email = value?.Trim() ?? string.Empty;
    }

    // The rules repeat the Identity password options, so they are also checked in the browser.
    [Required]
    [StringLength(PasswordMaxLength, MinimumLength = PasswordMinLength)]
    [RegularExpression(PasswordPattern, ErrorMessage = "The password needs an uppercase letter, a lowercase letter and a digit.")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please confirm the password.")]
    [Compare(nameof(Password), ErrorMessage = "The passwords do not match.")]
    [DataType(DataType.Password)]
    [Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = string.Empty;
}
