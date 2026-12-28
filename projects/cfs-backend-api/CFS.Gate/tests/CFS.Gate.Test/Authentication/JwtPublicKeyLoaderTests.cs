using System.Security.Cryptography;
using CFS.Gate.Api.Authentication;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace CFS.Gate.Test;

public sealed class JwtPublicKeyLoaderTests
{
    [Fact]
    public void LoadsMultipleRsaPublicKeysWithKids()
    {
        using var rsa1 = RSA.Create(2048);
        using var rsa2 = RSA.Create(2048);

        var options = new JwtOptions
        {
            Issuer = "CFS.Admin",
            Audience = "cfs-api",
            Keys =
            [
                new JwtPublicKeyOptions
                {
                    KeyId = "key-1",
                    PublicKeyPem = rsa1.ExportSubjectPublicKeyInfoPem()
                },
                new JwtPublicKeyOptions
                {
                    KeyId = "key-2",
                    PublicKeyPem = rsa2.ExportSubjectPublicKeyInfoPem()
                }
            ]
        };

        var keys = JwtPublicKeyLoader.LoadAll(options, new TestHostEnvironment());

        Assert.Equal(2, keys.Count);
        Assert.Contains(keys, x => x.KeyId == "key-1" && x is RsaSecurityKey);
        Assert.Contains(keys, x => x.KeyId == "key-2" && x is RsaSecurityKey);
    }

    [Fact]
    public void RejectsPrivatePem()
    {
        using var rsa = RSA.Create(2048);

        var options = new JwtOptions
        {
            Issuer = "CFS.Admin",
            Audience = "cfs-api",
            Keys =
            [
                new JwtPublicKeyOptions
                {
                    KeyId = "bad",
                    PublicKeyPem = rsa.ExportPkcs8PrivateKeyPem()
                }
            ]
        };

        var exception = Assert.Throws<InvalidOperationException>(() =>
            JwtPublicKeyLoader.LoadAll(options, new TestHostEnvironment()));

        Assert.Contains("PUBLIC key only", exception.Message);
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "CFS.Gate.Api.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
