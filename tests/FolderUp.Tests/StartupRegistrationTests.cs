using FolderUp.Win32.Services;

namespace FolderUp.Tests;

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

            service.Enable(@"C:\Program Files\AnAspect\FolderUp\FolderUp.exe", "--minimized");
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
