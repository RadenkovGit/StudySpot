using Microsoft.AspNetCore.Identity;
using StudySpot.ViewModels.Account;

namespace StudySpot.Services;

// Creates the first administrator. No web page uses it, only the create-admin command.
public interface IAdministratorProvisioningService
{
    Task<bool> AdministratorExistsAsync();

    // Creates a new account with both roles, but only while there is no administrator.
    // Existing accounts are never changed, and a failure leaves no account behind.
    Task<IdentityResult> CreateFirstAsync(RegisterViewModel model);
}
