using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using StudySpot.Common;
using StudySpot.Data;
using StudySpot.Data.Entities;
using StudySpot.ViewModels.Account;

namespace StudySpot.Services;

public class AdministratorProvisioningService : IAdministratorProvisioningService
{
    public const string AdministratorExistsCode = "AdministratorExists";
    public const string AdministratorExistsMessage = "An administrator already exists. No account was changed.";
    public const string EmailTakenMessage = "An account with this email address already exists. It was not changed.";

    private readonly StudySpotDbContext context;
    private readonly UserManager<ApplicationUser> userManager;

    public AdministratorProvisioningService(StudySpotDbContext context, UserManager<ApplicationUser> userManager)
    {
        this.context = context;
        this.userManager = userManager;
    }

    public async Task<bool> AdministratorExistsAsync()
    {
        return await context.UserRoles.AnyAsync(userRole => context.Roles.Any(role =>
            role.Id == userRole.RoleId && role.Name == RoleConstants.Administrator));
    }

    public async Task<IdentityResult> CreateFirstAsync(RegisterViewModel model)
    {
        // The same rules as on the registration page. Identity checks its own ones while creating the account.
        var errors = new List<ValidationResult>();

        if (!Validator.TryValidateObject(model, new ValidationContext(model), errors, validateAllProperties: true))
        {
            return IdentityResult.Failed(errors
                .Select(e => new IdentityError { Code = "Invalid", Description = e.ErrorMessage! })
                .ToArray());
        }

        await using var transaction = await context.Database.BeginTransactionAsync();

        // Writing the role first locks its row until the transaction ends. A second attempt waits here,
        // and after that it finds the administrator of the first one.
        await context.Roles
            .Where(r => r.Name == RoleConstants.Administrator)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.ConcurrencyStamp, Guid.NewGuid().ToString()));

        if (await AdministratorExistsAsync())
        {
            return Failure(AdministratorExistsCode, AdministratorExistsMessage);
        }

        var user = new ApplicationUser { UserName = model.Email, Email = model.Email };
        var result = await userManager.CreateAsync(user, model.Password);

        if (result.Succeeded)
        {
            result = await userManager.AddToRolesAsync(user, new[] { RoleConstants.User, RoleConstants.Administrator });
        }

        if (result.Succeeded)
        {
            await transaction.CommitAsync();

            return result;
        }

        var isTaken = result.Errors.Any(e => e.Code is nameof(IdentityErrorDescriber.DuplicateUserName)
            or nameof(IdentityErrorDescriber.DuplicateEmail));

        return isTaken ? Failure(nameof(IdentityErrorDescriber.DuplicateEmail), EmailTakenMessage) : result;
    }

    private static IdentityResult Failure(string code, string description)
        => IdentityResult.Failed(new IdentityError { Code = code, Description = description });
}
