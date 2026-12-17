using System.ComponentModel.DataAnnotations;
using static StudySpot.Common.ValidationConstants;

namespace StudySpot.ViewModels.Admin;

public class PlaceTypeFormViewModel
{
    private string name = string.Empty;

    // Trimmed on binding, so the length rule and the duplicate check see what is actually stored.
    [Required]
    [StringLength(PlaceTypeNameMaxLength, ErrorMessage = "The name can be at most {1} characters.")]
    public string Name
    {
        get => name;
        set => name = value?.Trim() ?? string.Empty;
    }
}
