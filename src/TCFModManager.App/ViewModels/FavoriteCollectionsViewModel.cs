using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TCFModManager.App.Localization;
using TCFModManager.App.Services;
using TCFModManager.Core.Models;
using TCFModManager.Core.Services;
using TCFModManager.Core.SpModLists;

namespace TCFModManager.App.ViewModels;

/// <summary>One favorited collection on the Favorites page, as it was when last read, and Favorite.</summary>
public sealed partial class FavoriteCollectionRow(FavoriteCollection favorite) : ObservableObject
{
    public int Id => favorite.Id;

    public string Slug => favorite.Slug;

    public string Title => favorite.Title ?? favorite.Id.ToString();

    public string? Author => favorite.Author;

    public string? Teaser => favorite.Teaser;

    public string? Cover => SitePictures.Loadable(favorite.Cover);

    // Unfavoriting keeps the row until the page is opened again, so a slip can be undone where it
    // was made - as on Followed authors.
    [ObservableProperty]
    private bool _isFavorite = true;

    [RelayCommand]
    private void ToggleFavorite()
    {
        if (IsFavorite) AppServices.Favorites.Remove(Id);
        else AppServices.Favorites.Restore(favorite);

        IsFavorite = !IsFavorite;
    }
}

//
// The collections favorited before 1.5.1, from Your Items. One this install has a copy of opens here;
// the others open on sp-mod.com.
//
public sealed partial class FavoriteCollectionsViewModel : LocalizedViewModel
{
    public ObservableCollection<FavoriteCollectionRow> Rows { get; } = [];

    public bool IsEmpty => Rows.Count == 0;

    public string CountText => LocalizationService.Text(Strings.Collection_ItemsCountFormat, Rows.Count);

    /// <summary>Re-reads the favorites.</summary>
    public void Refresh()
    {
        Rows.Clear();
        foreach (var favorite in AppServices.Favorites.All.OrderByDescending(f => f.AddedAt))
            Rows.Add(new FavoriteCollectionRow(favorite));

        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(CountText));
    }

    [RelayCommand]
    private static void Open(FavoriteCollectionRow? row)
    {
        if (row is null) return;

        if (PublicCollections.Stored(row.Id) is { } copy) AppServices.CollectionOverlay.Show(copy.Id);
        else MarkupActions.OpenInBrowser(SpModListAddress.For(row.Id, row.Slug));
    }

    [RelayCommand]
    private static void BrowseCollections() => MarkupActions.OpenInBrowser(SpModListAddress.AllLists);
}
