using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

public class DatabaseSafetyTests
{
    [Theory]
    [InlineData("MiNetDb")]
    [InlineData("MiNet")]
    [InlineData("master")]
    [InlineData("MiNetAuditTests_existing")]
    [InlineData("MiNetAuditTests_00000000000000000000000000000000]")]
    public void GuardRejectsAnyDatabaseOutsideExactOwnedGuid(string candidate)
    {
        const string owned = "MiNetAuditTests_0123456789abcdef0123456789abcdef";
        Assert.Throws<InvalidOperationException>(() => OwnedLocalDb.ValidateOwnedName(candidate, owned));
    }

    [Fact]
    public void PrefixAloneNeverAuthorizesAnotherFixturesDatabase()
    {
        const string owned = "MiNetAuditTests_0123456789abcdef0123456789abcdef";
        const string other = "MiNetAuditTests_aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        Assert.Throws<InvalidOperationException>(() => OwnedLocalDb.ValidateOwnedName(other, owned));
        OwnedLocalDb.ValidateOwnedName(owned, owned);
    }
}
