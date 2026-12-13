using Microsoft.AspNetCore.Identity;
using static StudySpot.Common.RoleConstants;

namespace StudySpot.Data;

public static class RoleSeeder
{
    // Expects the database migrations to be applied already. Errors stop the application from starting.
    public static async Task SeedRolesAsync(this IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

        foreach (var roleName in new[] { User, Administrator })
        {
            if (await roleManager.RoleExistsAsync(roleName))
            {
                continue;
            }

            var result = await roleManager.CreateAsync(new IdentityRole(roleName));

            if (!result.Succeeded)
            {
                var errors = string.Join(" ", result.Errors.Select(e => e.Description));

                throw new InvalidOperationException($"Role '{roleName}' could not be created. {errors}");
            }
        }
    }
}
