using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace StudySpot.ViewModels.Reviews;

public class ReviewEditViewModel : ReviewFormViewModel
{
    [BindNever]
    public int Id { get; set; }
}
