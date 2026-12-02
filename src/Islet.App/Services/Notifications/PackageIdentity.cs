namespace Islet.App.Services;

internal static class PackageIdentity
{
    // True when the sparse package is registered and this exe runs with its identity.
    public static bool Present { get; } = Check();

    private static bool Check()
    {
        try
        {
            return Windows.ApplicationModel.Package.Current is not null;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
