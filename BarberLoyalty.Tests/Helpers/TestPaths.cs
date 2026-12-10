namespace BarberLoyalty.Tests.Helpers;

// Some tests check files of the web project as they are on disk.
internal static class TestPaths
{
    public static string WebProject { get; } = FindWebProject();

    public static string WebRoot => Path.Combine(WebProject, "wwwroot");

    private static string FindWebProject()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "BarberLoyalty.slnx")))
            {
                return Path.Combine(directory.FullName, "BarberLoyalty.Web");
            }
        }

        throw new DirectoryNotFoundException("BarberLoyalty.slnx was not found above the test output folder.");
    }
}
