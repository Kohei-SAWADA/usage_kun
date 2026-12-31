using System.IO;
using UsageKun.Core;

namespace UsageKun.App;

/// A live verification run starts with the user's selected sources and
/// existing sync decision. All settings writes stay in a temporary folder.
internal sealed class VerifySession : IDisposable
{
    internal const string Title = "usage_kun LIVE VERIFY";
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("usage-kun-verify-");
    internal AppConfigStore Settings { get; }

    internal VerifySession(AppConfigStore profile)
    {
        try
        {
            // Load validates the saved approval, including duplicate keys.
            // Only typed preferences travel to the temporary settings file.
            var config = profile.Load();
            Settings = new AppConfigStore(Path.Combine(_folder.FullName, "verify.json"));
            if (config.SyncApproved) Settings.SaveWithSyncApproval(config);
            else Settings.Save(config);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        try { _folder.Delete(recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
