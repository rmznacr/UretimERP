using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace UretimERP.Modules.Identity;

public static class IdentitySetup
{
    public const string AdminRole = "Admin";
    public const string ViewerRole = "Viewer";

    public static async Task InitializeAsync(IServiceProvider services, IHostEnvironment environment, IConfiguration config)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        if (environment.IsDevelopment()) await db.Database.MigrateAsync();

        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        foreach (var role in new[] { AdminRole, ViewerRole })
        {
            if (!await roles.RoleExistsAsync(role))
            {
                var result = await roles.CreateAsync(new IdentityRole<Guid>(role));
                if (!result.Succeeded) throw new InvalidOperationException("Identity role initialization failed.");
            }
        }

        if (!environment.IsDevelopment() || !config.GetValue<bool>("Bootstrap:Enabled")) return;
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        if (await users.Users.AnyAsync()) return;
        var email = config["Bootstrap:AdminEmail"];
        var password = config["Bootstrap:AdminPassword"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("Development bootstrap requires AdminEmail and AdminPassword.");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
        var create = await users.CreateAsync(user, password);
        if (!create.Succeeded) throw new InvalidOperationException("Development admin bootstrap failed. Check password policy and email format.");
        var assign = await users.AddToRoleAsync(user, AdminRole);
        if (!assign.Succeeded) throw new InvalidOperationException("Development admin role assignment failed.");
        await transaction.CommitAsync();
    }
}
