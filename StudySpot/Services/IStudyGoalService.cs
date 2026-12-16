using StudySpot.ViewModels.Statistics;
using StudySpot.ViewModels.StudyGoals;

namespace StudySpot.Services;

// Study goals are personal: every method works only with the goals of the given user.
// Goals of past weeks can be seen, but not changed.
public interface IStudyGoalService
{
    DateOnly Today { get; }

    // The goal of the current week and one page of the goals of the other weeks, the latest first,
    // each with the time of the study sessions of its week.
    Task<StudyGoalIndexViewModel> GetOverviewAsync(string userId, int page);

    // The goal of the summarized week, or null when there is none. Its studied time is the total of the summary,
    // so the sessions are not added up again.
    Task<StudyGoalListItemViewModel?> GetCurrentAsync(WeekSummaryViewModel week, string userId);

    // Null when the goal does not exist or belongs to someone else.
    Task<StudyGoalListItemViewModel?> GetAsync(int id, string userId);

    // Whether a goal can be created now for the week of the date.
    Task<StudyGoalChangeResult> CheckWeekAsync(DateOnly date, string userId);

    Task<StudyGoalChangeResult> CreateAsync(StudyGoalFormViewModel model, string userId);

    Task<StudyGoalChangeResult> UpdateAsync(int id, int targetMinutes, string userId);

    Task<StudyGoalChangeResult> DeleteAsync(int id, string userId);
}
