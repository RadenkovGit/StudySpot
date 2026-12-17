using StudySpot.ViewModels.Admin;

namespace StudySpot.Services;

public interface IAdminDashboardService
{
    // Totals for the whole application, without any record of a particular user.
    // It is not limited to what the current user may see, so only administrators may reach it.
    Task<AdminDashboardViewModel> GetAsync();
}
