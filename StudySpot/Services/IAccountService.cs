using Microsoft.AspNetCore.Identity;
using StudySpot.Data.Entities;

namespace StudySpot.Services;

public interface IAccountService
{
    Task<IdentityResult> RegisterAsync(ApplicationUser user, string password);
}
