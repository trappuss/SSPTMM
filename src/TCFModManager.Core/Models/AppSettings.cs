using System.Text.Json.Serialization;
using TCFModManager.Core.ServerMap;

namespace TCFModManager.Core.Models;

// Persisted application settings.
public sealed class AppSettings
{
    public string? SptInstallPath { get; set; }

    // Fork (1.5.3): the SPT folders kept in Options > General - see SavedInstalls.
    public List<SavedInstall> SavedInstalls { get; set; } = [];

    // Fork (1.5.3): the SPT folder the last collection was applied to; undoing it is offered only there.
    public string? ListUndoInstall { get; set; }

    // Fork (SSPTMM): Workshop Home's "Getting started" list is finished with - all three steps done,
    // or hidden by hand. It does not come back either way.
    public bool GettingStartedDone { get; set; }

    // Fork (1.5.2): the Workshop's notice about pictures and public collections was closed. It
    // does not come back.
    public bool WorkshopNoticeClosed { get; set; }

    // Fork (1.5.2): Workshop (Experimental) leaves out the mods that are installed.
    public bool WorkshopSiteHidesInstalled { get; set; }

    //
    // Fork (SSPTMM): sharing collections with friends (see the App's CollectionSharing).
    //
    // ShareName is the name a shared collection says it is from - asked for once, in the Share
    // dialog. SharedFiles maps one of your own collections to the file this app keeps it in, inside
    // a folder you share (Dropbox, OneDrive, Google Drive...); FollowedFiles maps a friend's
    // collection to the file of theirs you follow, so you are told when they change it.
    //
    public string? ShareName { get; set; }

    public Dictionary<Guid, string> SharedFiles { get; set; } = [];

    public Dictionary<Guid, string> FollowedFiles { get; set; } = [];

    // Fork (SSPTMM): the Per page last picked on each page that has one, by page name (see
    // PageSizeMemory). Kept the moment it is picked, as a view choice rather than a filter, so it
    // outlasts Clear filters and a restart. 0 is Infinite.
    public Dictionary<string, int> PageSizes { get; set; } = [];

    // Fork (1.4.3): names you gave installed mods (Subscribed items > right-click > Rename...),
    // keyed "id:<sp-mod.com id>" or "name:<folder name>" - see App/Services/ModNicknames.
    public Dictionary<string, string> ModNames { get; set; } = [];

    // Fork (1.4.3): your notes on installed mods (right-click > Note...), keyed as ModNames.
    public Dictionary<string, string> ModNotes { get; set; } = [];

    // Fork (1.4.3): a colour of your own for an installed mod (right-click > Colour), "#RRGGBB",
    // keyed as ModNames. It is drawn in place of its group's colour.
    public Dictionary<string, string> ModColors { get; set; } = [];

    // Fork (1.4.3): updates you chose to skip, "id:<mod id>" or "addon:<addon id>" to the version
    // skipped. A newer version than that one is offered as usual.
    public Dictionary<string, string> SkippedUpdates { get; set; } = [];

    // Fork (1.4.3): Options > Look > Interface size, and Ctrl+= / Ctrl+- / Ctrl+0. 1 is 100%.
    public double InterfaceScale { get; set; } = 1.0;

    // Fork (SSPTMM): close the game when the SPT server stops - by Stop server, from its own window,
    // or a crash (the App's GameCloser). Off unless ticked on the Play page.
    public bool CloseGameWithServer { get; set; }

    // Fork (SSPTMM): mod tools hidden from the Play page, by ModTool.Key (the .exe's install-relative
    // path, lowercased). See ModTools.
    public List<string> HiddenModTools { get; set; } = [];

    // How long removed mods stay in the install's holding folder before they are deleted (R11, R15).
    public TCFModManager.Core.Services.RemovedModsRetention RemovedModsRetention { get; set; } =
        TCFModManager.Core.Services.RemovedModsRetention.FourteenDays;

    //
    // What this machine does with that install: whether anyone plays on it, and whether it runs a
    // Fika headless client. Together they decide which entries of a SERVED mod list are this
    // machine's to install - see InstallRole.ScopeFor.
    //
    // Two questions rather than one mode, because "dedicated headless" is just the second without
    // the first, and the machine that does both needs no value of its own.
    //
    // NULL MEANS NOT YET ANSWERED, which is why these are nullable and not plain bools. The app has
    // to tell "nobody has been asked" from "asked, and the answer was no" - the first is what makes
    // the setup prompt appear exactly once, and a plain false would make it either appear forever or
    // never. Absent from the file until answered, so an install that never meets the question keeps
    // a settings.json that says nothing about it.
    //
    // Nothing on disk can answer the first: a headless install has SPT.Server.exe like any other.
    // The headless launcher answers the second, and only the person setting the app up knows the
    // first, which is why it is asked at all rather than detected.
    //
    public bool? PlaysHere { get; set; }

    public bool? RunsHeadlessClient { get; set; }

    //
    // The Fika headless launcher, named outright, for a setup where it is not in the install folder.
    //
    // Detection looks at the top of the install folder and nowhere else, deliberately: the exe is
    // the whole signal that a machine is a headless, and every widening of that search so far has
    // either missed the real launcher or matched a player's one - see SptLaunchService. A path
    // somebody typed is not a guess, so it is the answer for any layout the search cannot reach,
    // including a manager sitting beside the SPT folder rather than inside it.
    //
    // Wins over detection when it points at a file that exists, and is ignored when it does not -
    // a moved or renamed exe falls back to the search rather than leaving the card dead.
    //
    public string? HeadlessLauncherPath { get; set; }

    //
    // Fork (1.4.8): a Fika headless client's own game folder, when it isn't this install. Applying
    // a collection then copies the mods it marks Headless there (HeadlessMirror). Null: none.
    //
    public string? HeadlessClientFolder { get; set; }

    //
    // Whether Start server on the Play page also opens the SPT launcher once the server is up -
    // up meaning listening on its port, which is when the launcher can reach it. Off by default:
    // a machine that hosts for others often has nobody playing on it.
    //
    public bool StartLauncherAfterServer { get; set; }

    //
    // Whether Start server (and its restart) runs the server with no console window. Its log is
    // still written to user/logs and shown on the Play page; Stop server asks it to stop with
    // Ctrl+C, as the window's close did. Off by default: the window is where SPT has always shown
    // what it is doing.
    //
    public bool HideServerWindow { get; set; }

    // Fork (1.4.7): Start server also starts the Fika headless client, once the server is up.
    public bool StartHeadlessWithServer { get; set; }

    //
    // Fork (SSPTMM 1.2.0): whether SSPTMM may ask GitHub for a newer release of itself (and
    // sp-mod.com for a newer Server Map mod, where that is in use) each time it starts. Null until
    // the user has answered the one-time question - nothing is asked of either before that. Check now
    // on About always works.
    //
    public bool? CheckForNewReleases { get; set; }

    //
    // Fork (SSPTMM): Play on the Play page starts the game itself - server, profile, the launcher's
    // checks, patches and bundles - instead of opening SPT's launcher (SptDirectLaunch). On by
    // default since round 47 (it was experimental, and off, up to 1.3.1); only used on SPT
    // 4.1.3 and later in 4.1, and Play opens SPT's launcher on any other.
    //
    // A settings file that names it keeps what it says - "false" there may be a choice or only what
    // 1.2.x wrote for everybody, and switching it on for somebody who switched it off would be worse
    // than leaving it off for somebody who never looked. A file that does not name it (one that went
    // from before 1.2.0 straight to 1.3.0 or later, which write only what changes) gets the default.
    //
    public bool DirectLaunch { get; set; } = true;

    // The profile Play starts (its profile id), picked on the Play page. Null: the one SPT's launcher
    // last started, else the first.
    public string? DirectLaunchProfileId { get; set; }

    //
    // Fork (1.4.3): the server Play starts the game against, as "host:port" - a Fika host or anyone's
    // SPT server on another PC. Null: this PC's own, started first when it is not running.
    //
    public string? PlayServerAddress { get; set; }

    // Servers added on the Play card (... > Add a server...). Those added in SPT's launcher are read
    // from its settings and listed beside these, not copied here.
    public List<PlayServerEntry> PlayServers { get; set; } = [];

    //
    // "host:port" -> the SHA-256 thumbprint of the certificate that server showed the first time
    // Play reached it. SPT's certificate is self-signed for localhost and fails the usual checks at
    // any other address, so this is the check that means anything (ServerMap/ServerCertificatePin).
    //
    public Dictionary<string, string> PlayServerPins { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // Fork (1.4.7): by server address, the server mods its collection was last made from (HostMods
    // .Key) - so the ones taken out of that collection since are not offered again.
    public Dictionary<string, List<string>> PlayServerModsSeen { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    //
    // Fork (1.4.3, experimental): Options > Play with Fika - the Play card's options for other PCs'
    // servers and a Fika host's notes. Null: Automatic, on when Fika is found in the install.
    //
    public bool? FikaOptions { get; set; }

    // Fork (1.4.8): Options > Public address in the invite - Copy invite asks PublicAddress for
    // this PC's address on the internet and puts it in the message. Off unless switched on.
    public bool FikaInvitePublicAddress { get; set; }

    // Minimise SSPTMM once the game has started from it, as SPT's launcher does by default.
    public bool MinimizeWhilePlaying { get; set; } = true;

    //
    // Whether a turn of the mouse wheel glides the page to where it takes it, as a browser does,
    // or jumps there at once. On by default; the distance per turn is the same either way.
    //
    public bool SmoothScrolling { get; set; } = true;

    //
    // Fork (1.4.3): the cards rising under the pointer and pages sliding in. On by default.
    //
    public bool Animations { get; set; } = true;

    //
    // Fork (round 47): Subscribed items draws each mod's own picture, blurred, behind its card and
    // List row, as Steam's rows have it (CardBackdrop). On by default; off for a PC that scrolls
    // the page slowly with it.
    //
    public bool CardPictures { get; set; } = true;

    //
    // Whether removing an item (Unsubscribe) asks first - what will be deleted, and what to do with
    // its config files. On by default; the question's "Don't ask again" turns it off. Unasked, an
    // item's config files are kept (set aside), never deleted.
    //
    public bool ConfirmUnsubscribe { get; set; } = true;

    //
    // Fork (1.4.7): whether closing SSPTMM while the SPT server runs asks first - closing does not
    // stop the server, which goes on running (with no window at all, if it was started hidden). On
    // by default; the question's "Don't ask again" turns it off.
    //
    public bool ConfirmCloseWithServer { get; set; } = true;

    //
    // Fork (1.4.3): with the SPT server or the game running, installing, removing, switching on or
    // off, undoing and applying a list ask "are you sure?" instead of refusing, as Mod Organizer 2
    // does. Off by default: files the game has open may not move. Restoring profiles is refused
    // either way - the server writes them back.
    //
    public bool AllowChangesWhileRunning { get; set; }

    //
    // Fork (1.4.11): Options > Experimental. Whether an update sp-mod.com reports as blocked is
    // held back (HeldBackUpdates). Off by default: its answer held back updates that were safe -
    // ECOT 2.0.2 and Shinni's 1.0 QuestsBackport 0.4.6 within a day of each other.
    //
    public bool HoldBackUpdates { get; set; }

    //
    // Fork (1.4.3): where the mod catalogue is read from - a mirror of sp-mod.com that answers the
    // same /api/v0, for when sp-mod.com is down. Null is sp-mod.com. Checked before it is kept;
    // used from the next start.
    //
    public string? CatalogSite { get; set; }

    //
    // Whether downloaded archives are kept (Data\Downloads, within ModArchiveCache's budget) so a
    // version installed again - subscribed to again, put back, a mod list re-applied - is not
    // downloaded again. On by default.
    //
    public bool KeepDownloads { get; set; } = true;

    //
    // The sp-mod.com authors followed from the Workshop pages, by their sp-mod.com user id (names
    // can change); the name is kept for showing. Their newest items head the Workshop's front page
    // and Browse can show only theirs, as Steam does for the authors you follow.
    //
    public List<FollowedAuthor> FollowedAuthors { get; set; } = [];

    //
    // sp-mod.com's public collections favorited from the Workshop pages (Steam's Favorite on a
    // collection), with what each looked like the last time it was opened here - so one its author
    // has changed since can say so.
    //
    public List<FavoriteCollection> FavoriteCollections { get; set; } = [];

    //
    // The two answers as the roles the rest of the app reasons about.
    //
    // An unanswered PlaysHere reads as yes. An install nobody has been asked about is overwhelmingly
    // somebody's own game, and the wrong guess in the other direction would filter a served list
    // down to the headless share on a machine with a player sitting at it.
    //
    [JsonIgnore]
    public InstallRoles Roles =>
        (PlaysHere is not false ? InstallRoles.Player : InstallRoles.None)
        | (RunsHeadlessClient is true ? InstallRoles.Headless : InstallRoles.None);

    // Whether the setup question has been put to anyone yet. Both halves, because a file written by
    // a build that only knew one of them is still a file that has not been answered.
    [JsonIgnore]
    public bool InstallRolesAnswered => PlaysHere is not null && RunsHeadlessClient is not null;

    // The app version whose update banner the user dismissed, so a release they've decided to skip
    // (a bug-fix one, most likely) stops raising the banner on every launch. It's compared as an
    // exact string, so anything published after it raises a fresh one.
    public string? DismissedAppUpdateVersion { get; set; }

    //
    // Which theme to use. Written as a name rather than a number, because settings.json is offered
    // for hand-editing on the Options page and "Theme": 2 would mean nothing to whoever opened it.
    //
    // Defaults to following Windows, so the app matches the rest of the desktop without anyone
    // having to find this setting - which is the point of supporting themes at all.
    //
    // This does mean an install upgrading from a build with no Theme key changes appearance on
    // first launch if Windows is set to light. That is deliberate rather than overlooked: the
    // alternative is a feature almost nobody discovers, and putting it back is one dropdown.
    //
    [JsonConverter(typeof(JsonStringEnumConverter<ThemePreference>))]
    public ThemePreference Theme { get; set; } = ThemePreference.FollowSystem;

    //
    // Which language the app's own text is read in, as a BCP-47 tag - "ru", "de", "pt-BR".
    //
    // NULL OR ABSENT MEANS FOLLOW WINDOWS, the same way Theme's default follows it: the app takes
    // the user's Windows display languages in their own order and uses the first one it has
    // resources for, and English when it has none of them. A tag is stored only once someone picks
    // a language on the Options page.
    //
    // A tag rather than an enum because languages are not a closed set - a translation arriving as
    // one more resource file should need no code. A tag with nothing behind it (a language dropped
    // from a later build, or a typo in a hand-edited file) is ignored and the default is used,
    // which is the rule this file already follows for a page default that no longer parses.
    //
    // Only the text follows this. Dates and numbers keep following the Windows regional setting,
    // which is a separate choice the user already made.
    //
    public string? Language { get; set; }

    //
    // Skips the "read the mod's page first" gate before anything is downloaded.
    //
    // Off by default, and turning it on is confirmed on the Options page, because the gate is not
    // busywork: a mod's page is where its author puts install steps, requirements, known conflicts
    // and warnings, and this app has no way to tell you which mods need reading before they will
    // work. Someone who knows their setup can reasonably turn it off; someone who doesn't should be
    // told what they are giving up first.
    //
    // Does not apply to this app's own update, which always asks - that page carries its release
    // notes.
    //
    public bool SkipModPageConfirmation { get; set; }

    //
    // Whether the Mod footprint page appears in the sidebar at all.
    //
    // OFF by default, deliberately. The page reads what each mod ships and describes how much of
    // the game it is positioned to touch - it times nothing and measures nothing, and what a mod
    // actually costs depends on hardware, settings and mod interactions it cannot see. Someone who
    // has read what it is can turn it on and take it for what it is; someone who meets a "Heavy"
    // label with no context is being handed a conclusion the app never made. Opt-in until the
    // measurement side of this exists to back it up.
    //
    public bool ShowModFootprintPage { get; set; }

    //
    // Whether the Installed page tags each mod with the mod lists it belongs to. On by default -
    // the badges are the point of having lists visible at all - but an install with several lists
    // puts a row of chips on every card, so it can be turned off to quieten the page down.
    //
    public bool ShowModListBadges { get; set; } = true;

    //
    // The hub's own tabs for Subscribed items and for Your collections, beside Workshop. Both on by
    // default; either can go for someone who reaches the page through Workshop > Your Items
    // instead. Hiding a tab hides nothing else: the page stays in that menu.
    //
    public bool ShowSubscribedItemsTab { get; set; } = true;

    public bool ShowCollectionsTab { get; set; } = true;

    // Fork (1.4.2): where the window opens and the hub's Home button goes (HomePageChoice).
    [JsonConverter(typeof(JsonStringEnumConverter<HomePageChoice>))]
    public HomePageChoice HomePage { get; set; } = HomePageChoice.Workshop;

    // The page last on screen, by its type's name - kept only while HomePage is LastPage.
    public string? LastPage { get; set; }

    //
    // A picture of the user's own behind the window, in place of the Steam grid: the copy of it
    // kept in Data\Background (so moving or deleting the original does not lose it), and how far
    // it is darkened, 0 to 0.9, so text stays readable over it. Null: the grid.
    //
    public string? BackgroundImage { get; set; }

    public double BackgroundDarkness { get; set; } = 0.55;

    // Fork (1.4.3): the picture blurred by this many pixels, 0 to 20 (Options > Look).
    public double BackgroundBlur { get; set; }

    // Fork (1.4.3): Options > Look. The accent as #RRGGBB; null for Steam blue.
    public string? AccentColor { get; set; }

    // Fork (1.4.3): OLED black - the pages black and their surfaces darker, in place of Steam's navy.
    public bool OledBlack { get; set; }

    // Fork (1.4.3): how much room the cards and rows on Subscribed items take.
    [JsonConverter(typeof(JsonStringEnumConverter<CardSize>))]
    public CardSize CardSize { get; set; } = CardSize.Normal;

    //
    // Where the main window opens and how big. Always present, the same as ServerMap below, and
    // never null for the same reason: this file is offered for hand-editing, so a "Window": null
    // written into it is a thing that happens rather than a thing to assume away.
    //
    public WindowSettings Window
    {
        get => _window;
        set => _window = value ?? new WindowSettings();
    }

    //
    // What the Installed and Browse pages open filtered and sorted to, saved from those pages
    // rather than set here - see PageDefaults.
    //
    // Null means the page has never had a default saved and uses the app's own, which is why these
    // two are nullable when everything else on this class has a value. Clearing a saved default
    // sets it back to null rather than writing out an object full of nothing.
    //
    public InstalledPageDefaults? InstalledDefaults { get; set; }

    public BrowsePageDefaults? BrowseDefaults { get; set; }

    //
    // Server Map. Always present in settings.json so the shape is obvious to anyone hand-editing
    // it, even on an install that never turns the page on.
    //
    // Never null, including when a hand-edited file says "ServerMap": null - this file is offered
    // for editing, so a null written into it is a thing that happens rather than a thing to assume
    // away.
    //
    public ServerMapSettings ServerMap
    {
        get => _serverMap;
        set => _serverMap = value ?? new ServerMapSettings();
    }

    // Monitor mode. Never null, for the same reason as ServerMap above.
    public MonitorSettings Monitor
    {
        get => _monitor;
        set => _monitor = value ?? new MonitorSettings();
    }

    // Update notifications. Never null, for the same reason as ServerMap above.
    public UpdateNotificationSettings UpdateNotifications
    {
        get => _updateNotifications;
        set => _updateNotifications = value ?? new UpdateNotificationSettings();
    }

    private ServerMapSettings _serverMap = new();

    private WindowSettings _window = new();

    private MonitorSettings _monitor = new();

    private UpdateNotificationSettings _updateNotifications = new();
}

//
// Where the Server Map server is and what it is trusted to be.
//
// Deliberately not derived from SptInstallPath: the address is the one the user already types into
// the SPT launcher, and the install's own http.json is stale on any Fika setup. See
// ServerMapEndpoint for why.
//
public sealed class ServerMapSettings
{
    //
    // Whether the Server map page appears in the sidebar at all.
    //
    // OFF by default and switched on deliberately, the same as the Mod footprint page: the map only
    // does anything if someone you play with runs an SPT server with the Server Map mod installed,
    // which most installs will not. A page that is empty for everyone except the people who set one
    // up is worth opting into rather than shipping to everyone.
    //
    // Kept in here rather than beside ShowModFootprintPage on AppSettings so the whole feature is
    // one object in settings.json - it is switched off and forgotten far more often than it is used.
    //
    public bool ShowPage { get; set; }

    // Host or IP as the user typed it. Empty means the feature is unconfigured, not off.
    public string? Host { get; set; }

    public int Port { get; set; } = ServerMapEndpoint.DefaultPort;

    //
    // SHA-256 thumbprint of the certificate this host presented the first time it was reached.
    //
    // Recorded on first connect and compared on every later one. SPT's certificate is self-signed
    // for localhost, so it fails the chain and hostname checks at any remote address - this is the
    // only check that means anything, and clearing it re-arms trust-on-first-use.
    //
    public string? PinnedThumbprint { get; set; }

    //
    // The server's shared key, as the operator sent it. Everything except the handshake needs it.
    //
    // Stored in the clear, which is honest about what it is: not a password and not tied to an
    // identity, just the string that says you were told about this server. It reaches settings.json,
    // which the Options page already invites people to open - anyone who can read that file can
    // already read the address it goes with.
    //
    public string? SharedKey { get; set; }

    //
    // This install's identity on every server map it reports to. Generated the first time it
    // reports and never changed after, so renaming the machine moves its row rather than adding a
    // second one. Kept per install, not per server: it identifies nobody, and servers never send it
    // back out.
    //
    public string? ClientId { get; set; }

    // The name this install shows on the map. Null means the computer's own name.
    public string? DisplayName { get; set; }

    //
    // Whether this install may report to a server, answered once per server (D9). A server with no
    // entry has not been asked. Keyed on the server's certificate where there is one, so the same
    // server reached over its LAN and its WAN address is asked once, and a different certificate is
    // a different server that is asked again.
    //
    public List<ServerMapConsent> ReportConsent { get; set; } = [];

    //
    // JsonIgnore because System.Text.Json serialises get-only properties by default, so these were
    // being written into settings.json - a file the Options page invites people to hand-edit, where
    // "IsConfigured": true reads as a switch you can flip and is in fact ignored on load.
    //
    [JsonIgnore]
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host);

    [JsonIgnore]
    public bool HasKey => !string.IsNullOrWhiteSpace(SharedKey);

    public ServerMapEndpoint ToEndpoint() => new(Host ?? string.Empty, Port, PinnedThumbprint, SharedKey);
}

// Fork (1.4.3): a server added on the Play card - see AppSettings.PlayServers.
public sealed class PlayServerEntry
{
    public string Name { get; set; } = string.Empty;

    public string Address { get; set; } = string.Empty;
}

// An author followed from the Workshop pages - see AppSettings.FollowedAuthors.
public sealed class FollowedAuthor
{
    public int Id { get; set; }

    public string? Name { get; set; }
}

// A public collection favorited from the Workshop pages - see AppSettings.FavoriteCollections.
public sealed class FavoriteCollection
{
    public int Id { get; set; }

    public string Slug { get; set; } = string.Empty;

    // As last read, for showing before its page is read again.
    public string? Title { get; set; }

    public string? Author { get; set; }

    public string? Cover { get; set; }

    public string? Teaser { get; set; }

    public DateTimeOffset AddedAt { get; set; }

    // What its page said the last time it was opened here: when it was last updated, and how many
    // items it had. Null until it has been opened once.
    public DateTimeOffset? SeenUpdatedAt { get; set; }

    public int? SeenItemCount { get; set; }
}

// Fork (1.5.3): an SPT folder on the list, with the settings that are its own while another is in use.
public sealed class SavedInstall
{
    public string Path { get; set; } = string.Empty;

    // Null: the folder's own name.
    public string? Name { get; set; }

    // Whether it has been in use since it was put on the list, so what is below is what it had.
    public bool Used { get; set; }

    public bool? PlaysHere { get; set; }

    public bool? RunsHeadlessClient { get; set; }

    public string? HeadlessLauncherPath { get; set; }

    public string? HeadlessClientFolder { get; set; }

    public string? DirectLaunchProfileId { get; set; }

    // The server picked on Play; the list of servers itself is shared.
    public string? PlayServerAddress { get; set; }
}

public sealed class ServerMapConsent
{
    // The server's pinned certificate thumbprint, or host:port for one reached before it was pinned.
    public string Server { get; set; } = "";

    public bool Allowed { get; set; }

    public DateTimeOffset AnsweredAt { get; set; }
}
