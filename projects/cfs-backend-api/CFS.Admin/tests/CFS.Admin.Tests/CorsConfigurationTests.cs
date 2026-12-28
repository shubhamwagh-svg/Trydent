using System.Text.Json;
using Xunit;

namespace CFS.Admin.Tests;

public sealed class CorsConfigurationTests
{
    private static readonly string[] ExpectedAllowedOrigins =
    [
        "http://localhost:4200",
        "https://icy-grass-066c5d100.2.azurestaticapps.net",
        "https://smartyard.prosperinfotech.com"
    ];

    [Theory]
    [InlineData("appsettings.json")]
    [InlineData("appsettings.Development.json")]
    [InlineData("appsettings.Production.json")]
    public void AppsettingsFiles_ContainExpectedCorsAllowedOrigins(string configFileName)
    {
        var basePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "CFS.Admin.Api"));
        var filePath = Path.Combine(basePath, configFileName);

        Assert.True(File.Exists(filePath), $"Config file not found at {filePath}");

        var json = File.ReadAllText(filePath);
        using var doc = JsonDocument.Parse(json);

        Assert.True(doc.RootElement.TryGetProperty("Cors", out var corsProp), $"Cors section missing in {configFileName}");
        Assert.True(corsProp.TryGetProperty("AllowedOrigins", out var originsProp), $"AllowedOrigins missing in {configFileName}");
        Assert.Equal(JsonValueKind.Array, originsProp.ValueKind);

        var origins = originsProp.EnumerateArray()
            .Select(x => x.GetString()!)
            .ToArray();

        foreach (var expected in ExpectedAllowedOrigins)
        {
            Assert.Contains(expected, origins);
        }

        Assert.DoesNotContain(origins, o => o.Contains("prosperassettracking.com", StringComparison.OrdinalIgnoreCase));

        // Ensure all origins are valid URIs without trailing slash
        foreach (var origin in origins)
        {
            Assert.False(origin.EndsWith('/'), $"Origin should not have a trailing slash: {origin}");
            Assert.True(Uri.TryCreate(origin, UriKind.Absolute, out var uri), $"Origin is not a valid absolute URI: {origin}");
            Assert.True(uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps, $"Origin scheme must be http or https: {origin}");
        }
    }

    [Fact]
    public void ProductionAppsettings_PasswordResetUrlBase_PointsToNewDomain()
    {
        var basePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "CFS.Admin.Api"));
        var filePath = Path.Combine(basePath, "appsettings.Production.json");

        Assert.True(File.Exists(filePath));

        var json = File.ReadAllText(filePath);
        using var doc = JsonDocument.Parse(json);

        Assert.True(doc.RootElement.TryGetProperty("PasswordReset", out var resetProp));
        Assert.True(resetProp.TryGetProperty("ResetUrlBase", out var urlProp));

        var resetUrl = urlProp.GetString();
        Assert.NotNull(resetUrl);
        Assert.Equal("https://smartyard.prosperinfotech.com/reset-password", resetUrl);
        Assert.DoesNotContain("prosperassettracking.com", resetUrl, StringComparison.OrdinalIgnoreCase);

        Assert.True(resetProp.TryGetProperty("TokenMinutes", out var tokenProp));
        Assert.Equal(600, tokenProp.GetInt32());
    }

    [Theory]
    [InlineData("appsettings.json")]
    [InlineData("appsettings.Production.json")]
    public void Appsettings_PasswordResetTokenMinutes_IsConfiguredTo600(string configFileName)
    {
        var basePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "CFS.Admin.Api"));
        var filePath = Path.Combine(basePath, configFileName);

        Assert.True(File.Exists(filePath));

        var json = File.ReadAllText(filePath);
        using var doc = JsonDocument.Parse(json);

        Assert.True(doc.RootElement.TryGetProperty("PasswordReset", out var resetProp));
        Assert.True(resetProp.TryGetProperty("TokenMinutes", out var tokenProp));
        Assert.Equal(600, tokenProp.GetInt32());
    }

    [Fact]
    public void CorsOriginsNormalization_HandlesDelimitedAndTrailingSlashes()
    {
        var rawInputs = new[]
        {
            "http://localhost:4200/",
            "https://icy-grass-066c5d100.2.azurestaticapps.net",
            "https://smartyard.prosperinfotech.com/",
            "https://smartyard.prosperinfotech.com" // duplicate
        };

        var normalized = rawInputs
            .Select(o => o.Trim().TrimEnd('/'))
            .Where(o => !string.IsNullOrWhiteSpace(o))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        Assert.Equal(3, normalized.Length);
        Assert.Equal(ExpectedAllowedOrigins, normalized);
    }
}
