using System.ComponentModel.DataAnnotations;
using static StudySpot.Common.ValidationConstants;

namespace StudySpot.ViewModels.Account;

public class LoginViewModel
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

    [Required]
    [StringLength(PasswordMaxLength)]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    [Display(Name = "Remember me")]
    public bool RememberMe { get; set; }
}
