using TCFModManager.Core.Models;
using TCFModManager.Core.Services;

namespace TCFModManager.App.Services;

//
// The public collections favorited before 1.5.1, kept in settings.json by their sp-mod.com id. They
// can be opened and taken out; favoriting one needed its page, which is no longer read.
//
public sealed class FavoriteCollections
{
    private readonly SettingsService _settings = new();
    private List<FavoriteCollection> _favorites;

    public FavoriteCollections() => _favorites = _settings.Load().FavoriteCollections ?? [];

    /// <summary>Raised after a favorite is taken out or put back.</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<FavoriteCollection> All => _favorites;

    public bool IsFavorite(int id) => _favorites.Any(f => f.Id == id);

    /// <summary>Takes a favorite out, and gives back what it was - for putting back exactly.</summary>
    public FavoriteCollection? Remove(int id)
    {
        if (_favorites.FirstOrDefault(f => f.Id == id) is not { } removed) return null;

        Save(list => list.RemoveAll(f => f.Id == id));
        AppLog.Info("Workshop", $"unfavorited collection {id}");
        return removed;
    }

    /// <summary>Puts back a favorite just taken out, as it was: what had been seen, and when it was
    /// added.</summary>
    public void Restore(FavoriteCollection favorite)
    {
        if (IsFavorite(favorite.Id)) return;

        Save(list => list.Add(favorite));
        AppLog.Info("Workshop", $"favorited collection {favorite.Id} again");
    }

    // Read, changed and written back whole, so a setting saved elsewhere since is not lost.
    private void Save(Action<List<FavoriteCollection>> change)
    {
        var settings = _settings.Load();
        var list = settings.FavoriteCollections ?? [];
        change(list);
        settings.FavoriteCollections = list;
        _settings.Save(settings);

        _favorites = list;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
