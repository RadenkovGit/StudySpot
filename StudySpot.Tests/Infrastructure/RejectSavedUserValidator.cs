using Microsoft.AspNetCore.Identity;
using StudySpot.Data.Entities;

namespace StudySpot.Tests.Infrastructure;

// Accepts a new user and rejects the next change to it, which is the role assignment.
public sealed class RejectSavedUserValidator : IUserValidator<ApplicationUser>
{
    public async Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user)
        => await manager.FindByIdAsync(user.Id) == null
            ? IdentityResult.Success
            : IdentityResult.Failed(new IdentityError { Code = "Rejected", Description = "Rejected by the test." });
}
