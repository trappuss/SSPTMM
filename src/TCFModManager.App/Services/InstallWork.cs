using TCFModManager.App.ViewModels;
using TCFModManager.Core.Services;

namespace TCFModManager.App.Services;

//
// Fork (1.5.3): whether the SPT folder may be changed now. Work on an install reads the folder in use
// as it goes, so changing it half-way would carry on in the other one. Used from the UI thread.
//
internal static class InstallWork
{
    private static readonly HashSet<object> Working = [];

    // Said by the pages whose work has no other sign: a collection being applied, Play starting SPT.
    public static void Set(object who, bool working)
    {
        if (working) Working.Add(who);
        else Working.Remove(who);
    }

    /// <summary>The same for the length of a method: <c>using var work = InstallWork.Hold();</c></summary>
    public static IDisposable Hold() => new Held();

    private sealed class Held : IDisposable
    {
        public Held() => Set(this, true);

        public void Dispose() => Set(this, false);
    }

    public static bool IsUnderWay =>
        Working.Count > 0
        || ModInstallService.Exclusive.CurrentCount == 0
        || AppServices.DownloadQueue.Items.Any(i => i.Status == DownloadQueueItemStatus.Installing)
        || AppServices.BrokenModFinder.IsRunning
        || AppServices.ModUpdateOverlay.IsOpen;
}
