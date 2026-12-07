using Microsoft.EntityFrameworkCore;
using TraceLinq.Data;
using TraceLinq.Data.Security;
using TraceLinq.Data.Seeding;

namespace TraceLinq.Tests;

/// <summary>The sample accounts get the well-known dev password unless the environment supplies another.</summary>
public class DbSeederTests
{
    private static AppDbContext NewDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static readonly string[] SampleAccounts = { "admin", "producer1", "inspector1", "warehouse1", "client1" };

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Without_a_custom_password_the_sample_password_is_used(string? custom)
    {
        using var db = NewDb();

        DbSeeder.Seed(db, custom);

        Assert.All(db.Users.ToList(), u => Assert.True(PasswordHasher.Verify(DbSeeder.SamplePassword, u.PasswordHash)));
        Assert.Equal(SampleAccounts.OrderBy(n => n), db.Users.Select(u => u.Username).ToList().OrderBy(n => n));
    }

    [Fact]
    public void A_custom_password_replaces_the_sample_one_on_every_account()
    {
        using var db = NewDb();

        DbSeeder.Seed(db, "Demo-Only-9xK2mQ");

        Assert.All(db.Users.ToList(), u =>
        {
            Assert.True(PasswordHasher.Verify("Demo-Only-9xK2mQ", u.PasswordHash));
            Assert.False(PasswordHasher.Verify(DbSeeder.SamplePassword, u.PasswordHash));
        });
    }

    [Fact]
    public void A_short_custom_password_is_refused_and_nothing_is_added()
    {
        using var db = NewDb();

        var error = Assert.Throws<ArgumentException>(() => DbSeeder.Seed(db, "short1"));

        Assert.Contains("at least " + DbSeeder.MinCustomPasswordLength, error.Message);
        Assert.Empty(db.Users);
    }

    [Fact]
    public void Seeding_again_does_not_change_existing_passwords()
    {
        using var db = NewDb();
        DbSeeder.Seed(db, "First-Password-77x");

        DbSeeder.Seed(db, "Second-Password-88y");

        var admin = db.Users.Single(u => u.Username == "admin");
        Assert.True(PasswordHasher.Verify("First-Password-77x", admin.PasswordHash));
        Assert.False(PasswordHasher.Verify("Second-Password-88y", admin.PasswordHash));
    }
}
