using RistoManager.Application.Configuration;

namespace RistoManager.UnitTests;

public sealed class AppRuntimeSettingsTests
{
    [Fact]
    public void DefaultSettings_AreValidAndUseExpectedShutdownTimeout()
    {
        var settings = AppRuntimeSettings.Default.Validate();

        Assert.Equal("RistoManager", settings.ApplicationName);
        Assert.Equal(5, settings.ShutdownTimeoutSeconds);
        Assert.Equal(TimeSpan.FromSeconds(5), settings.ShutdownTimeout);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(121)]
    public void Validate_RejectsShutdownTimeoutOutsideSupportedRange(int timeoutSeconds)
    {
        var settings = AppRuntimeSettings.Default with
        {
            ShutdownTimeoutSeconds = timeoutSeconds
        };

        Assert.Throws<ArgumentOutOfRangeException>(() => settings.Validate());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_RejectsMissingApplicationName(string applicationName)
    {
        var settings = AppRuntimeSettings.Default with
        {
            ApplicationName = applicationName
        };

        Assert.Throws<ArgumentException>(() => settings.Validate());
    }
}
