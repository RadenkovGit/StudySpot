using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace StudySpot.ViewModels.StudySessions;

public class StudySessionEditViewModel : StudySessionFormViewModel
{
    [BindNever]
    public int Id { get; set; }
}
