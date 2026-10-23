using Microsoft.AspNetCore.Identity;
using UretimERP.Modules.Identity;

namespace UretimERP.UnitTests;

public class IdentityTests
{
    [Fact]
    public void PasswordHasherRejectsWrongPassword()
    {
        var user = new AppUser { UserName = "user@example.test" };
        var hasher = new PasswordHasher<AppUser>();
        var hash = hasher.HashPassword(user, "StrongPassword123!");
        Assert.NotEqual("StrongPassword123!", hash);
        Assert.Equal(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(user, hash, "wrong"));
        Assert.NotEqual(PasswordVerificationResult.Failed, hasher.VerifyHashedPassword(user, hash, "StrongPassword123!"));
    }
}
