using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TCFModManager.App.Localization;
using TCFModManager.App.Services;
using TCFModManager.App.Views;
using TCFModManager.Core.Models;
using TCFModManager.Core.Services;

namespace TCFModManager.App.ViewModels;

//
// One item on a collection's page (Steam's collectionItem): the mod's picture, name, author and
// short description, and the square subscribe button - or, for an entry sp-mod.com cannot supply,
// the name alone and a note that it is installed by hand.
//
public sealed partial class WorkshopCollectionItem : ObservableObject
{
    public WorkshopCollectionItem(ModListEntry entry, Mod? mod, string? addonName)
    {
        Entry = entry;
        Mod = mod;
        _name = mod?.Name ?? addonName ?? entry.Name;
        IsAddon = entry.IsAddon;
        Note = mod is not null
            ? null
            : IsAddon ? Strings.Collection_AddonNote : Strings.Collection_ByHandNote;
    }

    private readonly string _name;

    // The stored entry.
    public ModListEntry Entry { get; }

    // The catalog listing, when the entry names a mod sp-mod.com has.
    public Mod? Mod { get; }

    public string Name => _name;

    public string? Author => Mod?.Owner?.Name;

    // Their sp-mod.com id, when the catalog has the item.
    public int? AuthorId => Mod?.Owner?.Id is > 0 ? Mod.Owner.Id : null;

    public string? Teaser => Mod?.Teaser;

    //
    // Fork (SSPTMM): Browse's card for the mod, for the same hover popup Browse and the item pages
    // show - picture, dates, SPT version and tags (CardHover.Card). Null for an addon or an entry the
    // catalog doesn't have, which keep the plain box with the name and teaser. Built when the row is.
    //
    public ModCardViewModel? HoverCard => _hoverCard ??= Mod is { } mod && !IsAddon ? AppServices.Browse.BuildCard(mod) : null;

    private ModCardViewModel? _hoverCard;

    public string? Thumbnail => Mod?.Thumbnail;

    public bool IsAddon { get; }

    // Subscribe here works for a mod the catalog has; an addon installs from its mod's page, and an
    // entry with no listing at all is installed by hand.
    public bool CanSubscribe => Mod is not null && !IsAddon;

    public string? Note { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SubscribeToolTip))]
    private bool _isInstalled;

    public string SubscribeToolTip => IsInstalled ? Strings.Collection_UnsubscribeToolTip : Strings.Collection_SubscribeToolTip;

    private string? _installedVersion;

    public void Refresh()
    {
        var installed = Mod is null ? null : AppServices.Browse.InstalledMatchFor(Mod);
        _installed = installed;
        IsInstalled = installed is not null;
        _installedVersion = installed?.InstalledVersion;
    }

    private InstalledModCardViewModel? _installed;

    /// <summary>The installed version, for the list of waiting updates.</summary>
    public string? InstalledVersion => _installedVersion;

    //
    // What Update all would update this item to, when it would update it at all.
    //
    // Exactly what Subscribed items' Update all would do, by its own rule
    // (InstalledViewModel.IsUpdatable) over the installed card - only when the card says an update for
    // this SPT is available (a newer release for the next SPT line only does not count), to the
    // listing and version it would pick.
    //
    // Never an addon (updated from its mod's page), a disabled mod sharing its folder with another,
    // or a version sp-mod.com holds back - Subscribed items leaves those too. Any other disabled mod
    // is switched on for its update and off again after, as there.
    //
    public UpdateTarget? PendingUpdate()
    {
        if (IsAddon || _installed is not { } installed) return null;

        return InstalledViewModel.IsUpdatable(installed) && InstalledViewModel.UpdateTo(installed) is { } to
            ? new UpdateTarget(Name, to.Mod, to.Version, installed.IsAppManaged, InstalledViewModel.KeepDisabled(installed))
            : null;
    }
}

//
// A collection's Workshop page (sharedfiles/filedetails for a collection): the title, the items
// with Subscribe to all / Unsubscribe from all / Save to Collection over them, and who made the
// items, beside them.
//
// One of this install's own mod lists, or its copy of one of sp-mod.com's public lists, as saved.
// Applying it is the Collections page's work, and this page hands over to it rather than doing it a
// second way - see SubscribeToAll.
//
public sealed partial class WorkshopCollectionViewModel : LocalizedViewModel, IModActionHost
{
    void IModActionHost.ShowActionMessage(string? message) => Message = message;

    public WorkshopCollectionViewModel(ModList list)
    {
        List = list;
        Name = list.Name;

        var catalog = PublicCollections.CatalogById();

        // An entry saved before sp-mod.com listed the mod has no id, only its GUID - DynamicMaps
        // Extended, saved while it was installed by hand. Found by that, as Subscribed items finds it.
        Dictionary<string, Mod>? byGuid = null;

        foreach (var entry in ModListEntries.Sorted(list.Entries))
        {
            Mod? mod = null;
            string? addonName = null;

            if (entry is { ModId: { } id, IsAddon: false } && catalog.TryGetValue(id, out var found)
                && !BrowseViewModel.IsSelf(found))
            {
                mod = found;
            }
            else if (entry is { ModId: null, IsAddon: false, Guid: { Length: > 0 } guid })
            {
                byGuid ??= catalog.Values
                    .Where(m => !string.IsNullOrWhiteSpace(m.Guid) && !BrowseViewModel.IsSelf(m))
                    .GroupBy(m => m.Guid!, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
                mod = byGuid.GetValueOrDefault(guid);
            }
            else if (entry is { ModId: { } addonId, IsAddon: true })
            {
                addonName = AppServices.Addons.ById(addonId)?.Name;
            }

            Items.Add(new WorkshopCollectionItem(entry, mod, addonName));
        }

        PostedText = SteamDates.Short(list.CreatedAt);
        UpdatedText = SteamDates.Short(list.UpdatedAt);
        LocalDescription = string.IsNullOrWhiteSpace(list.Description) ? null : list.Description.Trim();

        // Fork (1.5.1): a copy of a public list says whose it is and links back to its page.
        SiteUrl = PublicCollections.SourceUrl(list);
        if (SiteUrl is not null && !string.IsNullOrWhiteSpace(list.Source)) ListAuthor = list.Source;

        Finish();
    }

    private void Finish()
    {
        Authors = Items
            .Select(i => i.Author)
            .Where(a => !string.IsNullOrWhiteSpace(a))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(a => a, StringComparer.OrdinalIgnoreCase)
            .ToList()!;

        OnPropertyChanged(nameof(Authors));
        OnPropertyChanged(nameof(HasAuthors));
        OnPropertyChanged(nameof(ItemsCount));
        OnPropertyChanged(nameof(ItemsNumber));
        OnPropertyChanged(nameof(CreatedByTitle));
        OnPropertyChanged(nameof(IsEmpty));
        BuildHeaderArt();

        RefreshInstallState();
        AppServices.Browse.InstalledIndexChanged += OnInstalledIndexChanged;
        AppServices.HeldBack.Changed += OnHeldBackChanged;
    }

    /// <summary>The sp-mod.com page this list was copied from; null for one of the user's own.</summary>
    public string? SiteUrl { get; }

    public bool HasSiteUrl => SiteUrl is not null;

    /// <summary>Who made the public list this is a copy of; null for one of the user's own.</summary>
    public string? ListAuthor { get; }

    public bool HasListAuthor => ListAuthor is not null;

    // ------------------------------------------------------------------ header art

    //
    // Steam's collection page stands on a picture 948px wide and 470px high, under the title bar. A
    // list here has none of its own, so it is shown by what is in it rather than a picture made up:
    // eighteen of its items' pictures, six across and three down,
    // when it has that many different ones - or, with fewer, its first item's picture across the
    // whole header (repeating three pictures six times over looked like wallpaper).
    //
    private const int HeaderTiles = 18;

    public ObservableCollection<string> HeaderPictures { get; } = [];

    // The first item's picture, when there are too few for the tiles.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeaderImage))]
    [NotifyPropertyChangedFor(nameof(HasHeaderArt))]
    private string? _firstPicture;

    // The one picture across the header: its first item's.
    public string? HeaderImage => HeaderPictures.Count > 0 ? null : FirstPicture;

    public bool HasHeaderArt => HeaderImage is not null || HeaderPictures.Count > 0;

    public bool HasHeaderTiles => HeaderPictures.Count > 0;

    private void BuildHeaderArt()
    {
        HeaderPictures.Clear();

        var pictures = Items.Select(i => SitePictures.Loadable(i.Thumbnail)).Where(t => t is not null).Distinct().ToList();
        if (pictures.Count >= HeaderTiles)
        {
            foreach (var picture in pictures.Take(HeaderTiles)) HeaderPictures.Add(picture!);
        }

        FirstPicture = pictures.FirstOrDefault();
        OnPropertyChanged(nameof(HeaderImage));
        OnPropertyChanged(nameof(HasHeaderArt));
        OnPropertyChanged(nameof(HasHeaderTiles));
    }

    // A collection of this install's own: its description as written on the Collections page.
    public string? LocalDescription { get; }

    public bool HasDescription => LocalDescription is not null;

    // Steam's Share: the collection's address, to paste anywhere.
    [RelayCommand]
    private void CopyLink()
    {
        if (SiteUrl is null) return;

        try
        {
            System.Windows.Clipboard.SetText(SiteUrl);
            Message = Strings.Item_LinkCopied;
        }
        catch (System.Runtime.InteropServices.COMException ex)
        {
            AppLog.Debug("Collections", $"link not copied: {ex.Message}");
        }
    }

    // The stored list: one of this install's own, or its copy of a public one.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanManage))]
    private ModList? _list;

    public bool CanManage => List is not null;

    [ObservableProperty]
    private string _name = string.Empty;

    public ObservableCollection<WorkshopCollectionItem> Items { get; } = [];

    public IReadOnlyList<string> Authors { get; private set; } = [];

    public bool HasAuthors => Authors.Count > 0;

    public string ItemsTitle => Strings.Collection_ItemsHeader;

    public string ItemsCount => LocalizationService.Text(Strings.Collection_ItemsCountFormat, Items.Count);

    // The figure beside "Items" in the panel's stats, as Steam writes it: 1,234.
    public string ItemsNumber => Items.Count.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);

    public string CreatedByTitle => Strings.Collection_CreatedBy(Items.Count, Items.Count);

    public bool IsEmpty => Items.Count == 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPosted))]
    private string? _postedText;

    public bool HasPosted => PostedText is not null;

    [ObservableProperty]
    private string? _updatedText;

    // What the last action said.
    [ObservableProperty]
    private string? _message;

    private void OnInstalledIndexChanged(object? sender, EventArgs e) => RefreshInstallState();

    // sp-mod.com answered about what it holds back - often after this page was drawn, on a page
    // opened before Subscribed items. Update all and its list count again.
    private void OnHeldBackChanged(object? sender, EventArgs e)
    {
        AnnounceUpdates();
        if (_updateList?.IsOpen == true) OpenUpdateList();
    }

    private void RefreshInstallState()
    {
        foreach (var item in Items) item.Refresh();
        AnnounceUpdates();
    }

    // ------------------------------------------------------------------ Update all

    // How many of its subscribed items have a newer version for this SPT - the count on Update all.
    public int UpdatableCount => Items.Count(i => i.PendingUpdate() is not null);

    public bool HasUpdates => UpdatableCount > 0;

    public string UpdateAllLabel => Strings.Installed_UpdateAll(UpdatableCount);

    // Update all stays while its list is open, though the last update has just finished.
    public bool ShowsUpdateAll => HasUpdates || (_updateList?.IsOpen ?? false);

    private void AnnounceUpdates()
    {
        OnPropertyChanged(nameof(UpdatableCount));
        OnPropertyChanged(nameof(HasUpdates));
        OnPropertyChanged(nameof(ShowsUpdateAll));
        OnPropertyChanged(nameof(UpdateAllLabel));
    }

    //
    // Subscribed items' Update all, over this collection's items: each to the version for this SPT
    // version, asked and queued exactly as there - see ModUpdates.
    //
    [RelayCommand]
    private void UpdateAll() => QueueUpdates(Items.Select(i => i.PendingUpdate()).OfType<UpdateTarget>().ToList());

    private void QueueUpdates(IReadOnlyList<UpdateTarget> targets)
    {
        if (targets.Count == 0) return;

        var (said, queued) = ModUpdates.Queue(targets);
        Message = said;
        if (queued) AppLog.Info("Collections", $"queued {targets.Count} update(s) from collection {Name}");
    }

    //
    // Fork (1.4.3): Subscribed items' list of waiting updates (UpdateList), over this collection's
    // items - each updated as Update all would. No Skip: that is Subscribed items'.
    //
    private UpdateList? _updateList;

    public UpdateList UpdateList => _updateList ??= CreateUpdateList();

    private UpdateList CreateUpdateList()
    {
        var list = new UpdateList(rows =>
        {
            var ids = rows.Select(r => r.ModId).ToHashSet();
            QueueUpdates(Items.Select(i => i.PendingUpdate()).OfType<UpdateTarget>().Where(t => ids.Contains(t.Mod.Id)).ToList());
        });
        list.Changed += (_, _) => OnPropertyChanged(nameof(ShowsUpdateAll));
        return list;
    }

    public void OpenUpdateList() =>
        UpdateList.Open([.. Items
            .Select(i => (Item: i, Target: i.PendingUpdate()))
            .Where(p => p.Target is not null)
            .Select(p => new UpdateListEntry(
                p.Target!.Value.Mod.Id,
                p.Target.Value.Title,
                p.Item.Thumbnail,
                p.Item.InstalledVersion,
                p.Target.Value.Version,
                IsHandInstalled: !p.Target.Value.IsAppManaged,
                IsDisabled: p.Target.Value.KeepDisabled is not null))]);

    /// <summary>Stops listening once the page is closed or replaced.</summary>
    public void Detach()
    {
        AppServices.Browse.InstalledIndexChanged -= OnInstalledIndexChanged;
        AppServices.HeldBack.Changed -= OnHeldBackChanged;
        _updateList?.Detach();
    }

    // ------------------------------------------------------------------ one item

    [RelayCommand]
    private async Task OpenItemAsync(WorkshopCollectionItem? item)
    {
        if (item?.Mod is { } mod)
        {
            if (await AppServices.Browse.LoadDetailsAsync(mod) is { } failed) Message = failed;
            return;
        }

        // An addon: its mod's page at the Addons tab, which installs it - or, when the catalog does
        // not have that mod, the addon's page on sp-mod.com.
        if (item?.Entry is not { IsAddon: true, ModId: { } addonId } || AppServices.Addons.ById(addonId) is not { } addon) return;

        if (addon.ModId is { } parentId && PublicCollections.CatalogById().GetValueOrDefault(parentId) is { } parent)
        {
            if (await AppServices.Browse.LoadDetailsAsync(parent, openAddons: true) is { } failed) Message = failed;
        }
        else if (addon.DetailUrl is { } url)
        {
            MarkupActions.OpenInBrowser(url);
        }
    }

    // The square button: Subscribe, or - subscribed - Unsubscribe, through the same code the item
    // page's buttons use.
    // Each row on its own: one row's removal (seconds, with a rescan) must not disable the rest.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ToggleSubscribeAsync(WorkshopCollectionItem? item)
    {
        if (item?.Mod is not { } mod || !item.CanSubscribe) return;

        var said = item.IsInstalled ? await ModActions.UnsubscribeAsync(mod) : await ModActions.SubscribeAsync(mod);
        if (said is not null) Message = said;
    }

    // An author chip in the right-hand panel: their Workshop page.
    [RelayCommand]
    private static void OpenAuthor(string? author)
    {
        if (author is not null) ModActions.ShowAuthor(author);
    }

    // The name after an item's "Created by": their Workshop page.
    [RelayCommand]
    private static void OpenItemAuthor(WorkshopCollectionItem? item)
    {
        if (item?.Author is { } author) ModActions.ShowAuthor(author, item.AuthorId);
    }

    // The page a public list was copied from.
    [RelayCommand]
    private void OpenOnSite()
    {
        if (SiteUrl is { } url) MarkupActions.OpenInBrowser(url);
    }

    // Who made a public collection: their Workshop page, here.
    [RelayCommand]
    private void OpenListAuthor()
    {
        if (ListAuthor is { } name) ModActions.ShowAuthor(name);
    }

    // ------------------------------------------------------------------ the whole collection

    //
    // Steam's Subscribe to all: add the items (Add Only), or make the subscriptions exactly this
    // collection (Overwrite My Subscriptions), which Steam asks about twice. Here that is applying
    // the list additively or exclusively - and applying is the Collections page's, which shows what
    // will happen before anything does. So the answer is carried there, as that page's preview.
    //
    [RelayCommand]
    private void SubscribeToAll()
    {
        if (List is not { } target) return;

        //
        // Fork (SSPTMM): for a collection a friend shared - one that came from someone else, not a
        // public one - matching it exactly is the green default, so a group ends up on the same set;
        // Add Only stays one click away. Steam's own order otherwise.
        //
        var friends = !target.IsEditable && SiteUrl is null;
        var answer = SteamDialog.Show(
            Strings.Collection_SubscribeAllTitle,
            Strings.Collection_SubscribeAllBody,
            new SteamDialogChoice(Strings.Collection_AddOnly, friends ? SteamDialogButton.Blue : SteamDialogButton.Green, IsDefault: !friends),
            new SteamDialogChoice(Strings.Collection_Overwrite, friends ? SteamDialogButton.Green : SteamDialogButton.Blue, IsDefault: friends),
            new SteamDialogChoice(Strings.Common_Cancel, SteamDialogButton.Grey));

        ModListPolicy policy;
        switch (answer)
        {
            case 0:
                policy = ModListPolicy.Additive;
                break;
            case 1:
                var sure = SteamDialog.Show(
                    Strings.Collection_Overwrite,
                    Strings.Collection_OverwriteBody,
                    new SteamDialogChoice(Strings.Collection_OverwriteYes, SteamDialogButton.Green),
                    new SteamDialogChoice(Strings.Collection_SaveCurrent, SteamDialogButton.Blue),
                    new SteamDialogChoice(Strings.Common_Cancel, SteamDialogButton.Grey));

                if (sure == 1)
                {
                    // Capturing what is installed now is the Collections page's first box.
                    ModListsViewModel.Request(new ModListsRequest(null, null));
                    AppNavigation.Navigate(typeof(ModListsPage));
                    return;
                }

                if (sure != 0) return;
                policy = ModListPolicy.Exclusive;
                break;
            default:
                return;
        }

        ModListsViewModel.Request(new ModListsRequest(target.Id, policy));
        AppNavigation.Navigate(typeof(ModListsPage));
    }

    //
    // Steam's Unsubscribe from all takes every item out of the subscriptions. Here that is asked once
    // for the lot: set the installed ones aside (disabled - each comes back with a click on
    // Subscribed items), or remove them (files deleted, config files copied aside first). Both go
    // through the Subscribed items page's own code.
    //
    [RelayCommand]
    private async Task UnsubscribeFromAllAsync()
    {
        var installed = Items.Where(i => i is { IsInstalled: true, Mod: not null }).Select(i => i.Mod!.Id).ToHashSet();
        if (installed.Count == 0)
        {
            Message = Strings.Collection_NothingInstalled;
            return;
        }

        var answer = SteamDialog.Show(
            Strings.Collection_UnsubscribeAll,
            Strings.Collection_UnsubscribeAllBody(installed.Count, installed.Count),
            new SteamDialogChoice(Strings.Collection_SetAside, SteamDialogButton.Green, IsDefault: true),
            new SteamDialogChoice(Strings.Collection_RemoveAll, SteamDialogButton.Blue),
            new SteamDialogChoice(Strings.Common_Cancel, SteamDialogButton.Grey));

        if (answer is not (0 or 1)) return;

        var page = InstalledViewModel.ForActions;
        Message = (answer == 0
            ? await page.DisableModsAsync(installed)
            : await page.RemoveModsAsync(installed)) ?? Message;
    }

    // Steam's Save to Collection: a copy of this collection, under a new name.
    [RelayCommand]
    private void SaveToCollection()
    {
        var name = new System.Windows.Controls.TextBox
        {
            Style = (System.Windows.Style)System.Windows.Application.Current.FindResource("SteamSearchField"),
            Height = 34,
            Text = LocalizationService.Text(Strings.Collection_CopyNameFormat, Name),
            Margin = new System.Windows.Thickness(0, 10, 0, 0),
        };

        var body = new System.Windows.Controls.StackPanel { MinWidth = 420 };
        body.Children.Add(new System.Windows.Controls.TextBlock { Text = Strings.Collection_NamePrompt });
        body.Children.Add(name);

        var answer = SteamDialog.Show(
            Strings.Collection_SaveToCollection,
            body,
            new SteamDialogChoice(Strings.Collection_Save, SteamDialogButton.Green, IsDefault: true),
            new SteamDialogChoice(Strings.Common_Cancel, SteamDialogButton.Grey));

        if (answer != 0 || string.IsNullOrWhiteSpace(name.Text)) return;

        if (List is not { } list) return;

        var copy = AppServices.ModLists.Fork(list.Id, name.Text.Trim(), DateTimeOffset.UtcNow);
        Message = LocalizationService.Text(Strings.Collection_SavedFormat, copy.Name);
    }

    // The Collections page, with this list chosen, for everything else - renaming, what it applies
    // as, sharing.
    [RelayCommand]
    private void Manage()
    {
        if (List is null) return;

        ModListsViewModel.Request(new ModListsRequest(List.Id, null));
        AppNavigation.Navigate(typeof(ModListsPage));
    }
}
