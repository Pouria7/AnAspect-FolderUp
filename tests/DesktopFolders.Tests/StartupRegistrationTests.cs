using DesktopFolders.Win32.Services;

namespace DesktopFolders.Tests;

public sealed class StartupRegistrationTests
{
    [Fact]
    public void EnableIsEnabledDisable_RoundTripsInPerUserRunKey()
    {
        string tempValueName = $"AnAspectFolderUp_Test_{Guid.NewGuid():N}";
        var service = new RegistryStartupService(tempValueName);

        try
        {
            Assert.False(service.IsEnabled());

            service.Enable(@"C:\Program Files\FolderUp\DesktopFolders.App.exe", "--minimized");
            Assert.True(service.IsEnabled());

            service.Disable();
            Assert.False(service.IsEnabled());
        }
        finally
        {
            service.Disable();
        }
    }
}
