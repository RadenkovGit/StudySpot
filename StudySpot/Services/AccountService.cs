using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using StudySpot.Common;
using StudySpot.Data;
using StudySpot.Data.Entities;

namespace StudySpot.Services;

public class AccountService : IAccountService
{
    private readonly StudySpotDbContext context;
    private readonly UserManager<ApplicationUser> userManager;

    public AccountService(StudySpotDbContext context, UserManager<ApplicationUser> userManager)
    {
        this.context = context;
        this.userManager = userManager;
    }

    public async Task<IdentityResult> RegisterAsync(ApplicationUser user, string password)
    {
        // The account and its role are saved together, so a failure leaves neither of them behind.
        await using var transaction = await context.Database.BeginTransactionAsync();

        try
        {
            var result = await userManager.CreateAsync(user, password);

            if (result.Succeeded)
            {
                result = await userManager.AddToRoleAsync(user, RoleConstants.User);
            }

            if (result.Succeeded)
            {
                await transaction.CommitAsync();
            }

            return result;
        }
        catch (DbUpdateException)
        {
            // Two requests can both pass the duplicate check, and then the unique index rejects the second one.
            await transaction.RollbackAsync();

            if (await userManager.FindByNameAsync(user.UserName!) == null)
            {
                throw;
            }

            return IdentityResult.Failed(userManager.ErrorDescriber.DuplicateUserName(user.UserName!));
        }
    }
}
