using MiNet.Tests.Infrastructure;

namespace MiNet.Tests;

public class DatabaseSafetyTests
{
    [Theory]
    [InlineData("MINET")]
    [InlineData("SYS")]
    [InlineData("SYSTEM")]
    [InlineData("MINET_TEST_ADMIN")]
    [InlineData("MINET_TEST_existing")]
    [InlineData("MINET_TEST_0000000000000000\"")]
    public void GuardRejectsAnyDatabaseOutsideExactOwnedGuid(string candidate)
    {
        const string owned = "MINET_TEST_0123456789ABCDEF";
        Assert.Throws<InvalidOperationException>(() => OwnedOracleSchema.ValidateOwnedName(candidate, owned));
    }

    [Fact]
    public void PrefixAloneNeverAuthorizesAnotherFixturesDatabase()
    {
        const string owned = "MINET_TEST_0123456789ABCDEF";
        const string other = "MINET_TEST_AAAAAAAAAAAAAAAA";
        Assert.Throws<InvalidOperationException>(() => OwnedOracleSchema.ValidateOwnedName(other, owned));
        OwnedOracleSchema.ValidateOwnedName(owned, owned);
    }
}
