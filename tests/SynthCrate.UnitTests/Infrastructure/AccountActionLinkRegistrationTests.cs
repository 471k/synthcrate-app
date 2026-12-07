using System.Security.Cryptography;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using SynthCrate.Application.Account;
using SynthCrate.Infrastructure.Extensions;

namespace SynthCrate.UnitTests.Infrastructure;

/// <summary>
/// D51 (AC1): which signing key each configuration and environment gets for the emailed account-confirmation links.
/// No key in Development or the test environment: one generated for the process. No key anywhere else: the app
/// refuses to start. A key that is set but unusable refuses everywhere. The keys below are generated per run.
/// </summary>
public class AccountActionLinkRegistrationTests
{
    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "SynthCrate.API";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static AccountActionLinkOptions Options(string? key) => new() { Key = key };

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    public void NoKey_InDevelopmentOrTesting_GetsAnEphemeral32ByteKey_DifferentEachTime(string environment)
    {
        AccountActionLinkKey first = AccountActionLinkRegistration.ResolveKey(Options(null), new Env(environment));
        AccountActionLinkKey second = AccountActionLinkRegistration.ResolveKey(Options(""), new Env(environment));

        first.Ephemeral.Should().BeTrue();
        first.Bytes.Should().HaveCount(32);
        second.Bytes.Should().NotEqual(first.Bytes);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("production")]
    [InlineData("Test")]
    public void NoKey_AnywhereElse_RefusesToStart(string environment)
    {
        foreach (string? key in new[] { null, "", "   " })
        {
            Action act = () => AccountActionLinkRegistration.ResolveKey(Options(key), new Env(environment));

            act.Should().Throw<InvalidOperationException>().WithMessage(AccountActionLinkRegistration.MissingKeyMessage);
        }
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    [InlineData("Production")]
    public void AConfiguredKey_IsUsedAsItIs_InEveryEnvironment(string environment)
    {
        byte[] key = RandomNumberGenerator.GetBytes(48);

        AccountActionLinkKey resolved = AccountActionLinkRegistration.ResolveKey(Options(Convert.ToBase64String(key)), new Env(environment));

        resolved.Ephemeral.Should().BeFalse();
        resolved.Bytes.Should().Equal(key);
    }

    [Theory]
    [InlineData("Development", "not base64!")]
    [InlineData("Production", "not base64!")]
    [InlineData("Development", "c2hvcnQta2V5")] // "short-key": decodes, but under 32 bytes
    [InlineData("Production", "c2hvcnQta2V5")]
    public void AnUnusableKey_RefusesToStart_EvenInDevelopment(string environment, string key)
    {
        Action act = () => AccountActionLinkRegistration.ResolveKey(Options(key), new Env(environment));

        act.Should().Throw<InvalidOperationException>().WithMessage(AccountActionLinkRegistration.UnusableKeyMessage);
    }

    [Fact]
    public void TheMessages_NameTheSetting_AndNeverAValue()
    {
        AccountActionLinkRegistration.MissingKeyMessage.Should().Contain("AccountActionLink__Key");
        string secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(8));

        Action act = () => AccountActionLinkRegistration.ResolveKey(Options(secret), new Env("Production"));

        act.Should().Throw<InvalidOperationException>().Which.Message.Should().NotContain(secret);
    }

    [Fact]
    public void AddAccountActionLinks_ReadsTheKeyFromConfiguration_AndRegistersTheServices()
    {
        byte[] key = RandomNumberGenerator.GetBytes(32);
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["AccountActionLink:Key"] = Convert.ToBase64String(key) })
            .Build();
        ServiceCollection services = new();

        services.AddAccountActionLinks(configuration, new Env("Production"));

        using ServiceProvider provider = services.BuildServiceProvider();
        provider.GetRequiredService<AccountActionLinkKey>().Bytes.Should().Equal(key);
        services.Should().Contain(d => d.ServiceType == typeof(IReauthProofService) && d.Lifetime == ServiceLifetime.Scoped);
        services.Should().Contain(d => d.ServiceType == typeof(IAccountProofVerifier) && d.ImplementationType == typeof(AccountProofVerifier));
        services.Should().Contain(d => d.ServiceType == typeof(SynthCrate.Domain.Interfaces.IReauthProofStore)
            && d.ImplementationType == typeof(SynthCrate.Infrastructure.Services.RedisReauthProofStore));
    }

    [Fact]
    public void AddAccountActionLinks_WithoutAKeyInProduction_Throws_SoTheHostNeverBuilds()
    {
        IConfiguration configuration = new ConfigurationBuilder().Build();

        Action act = () => new ServiceCollection().AddAccountActionLinks(configuration, new Env("Production"));

        act.Should().Throw<InvalidOperationException>().WithMessage(AccountActionLinkRegistration.MissingKeyMessage);
    }
}
