using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SmartEmergency.Domain.Common;

namespace SmartEmergency.Infrastructure.Identity;

// Creates the first Admin account (only if no Admin exists yet).
// Without it nobody can create operators, paramedics or hospital staff.
public static class AdminSeeder
{
    public static async Task SeedAdminAsync(this IServiceProvider services, IConfiguration configuration)
    {
        using var scope = services.CreateScope();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("AdminSeeder");

        var email = configuration["SeedAdmin:Email"];
        var password = configuration["SeedAdmin:Password"];

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            logger.LogWarning("SeedAdmin settings are missing, no admin account was created.");
            return;
        }

        try
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            // Already have an admin, nothing to do
            if ((await userManager.GetUsersInRoleAsync(Roles.Admin)).Count > 0)
                return;

            var admin = await userManager.FindByEmailAsync(email);
            if (admin is null)
            {
                admin = new ApplicationUser
                {
                    UserName = email,
                    Email = email,
                    EmailConfirmed = true,
                    FullName = configuration["SeedAdmin:FullName"] ?? "System Admin"
                };

                var created = await userManager.CreateAsync(admin, password);
                if (!created.Succeeded)
                {
                    logger.LogWarning("Admin account was not created: {Errors}",
                        string.Join(", ", created.Errors.Select(e => e.Description)));
                    return;
                }
            }

            var roleResult = await userManager.AddToRoleAsync(admin, Roles.Admin);

            if (!roleResult.Succeeded)
            {
                logger.LogWarning(
                    "Admin role assignment failed: {Errors}",
                    string.Join(", ", roleResult.Errors.Select(e => e.Description)));

                return;
            }

            logger.LogInformation("Admin account {Email} is ready.", email);

        }
        catch (Exception ex)
        {
            // e.g. database not created yet (run Update-Database first)
            logger.LogWarning(ex, "Admin seeding skipped.");
        }
    }
}