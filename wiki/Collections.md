# Collections

Collections are lists of mods, each at an exact version: your own, and the ones friends share.

## Your collections (the Collections tab)

![Your collections](https://raw.githubusercontent.com/trappuss/SSPTMM/main/docs/images/08-your-collections.png)

- **Create from installed mods** records what is enabled now, at the versions you have.
- **Add from code** / **Add from file** take a collection a friend shared.
- **Follow a shared file** follows a friend's collection in a shared folder (Dropbox, OneDrive,
  Google Drive, a network share) and keeps it up to date.
- **Add to Collection** on any mod (item page, Quick View, right-click) puts it in one of yours.

Open one for its page: **Manage in Collections** and **Share with friends**.

![Your collection](https://raw.githubusercontent.com/trappuss/SSPTMM/main/docs/images/08b-your-collection.png)

### Sharing

![Share with friends](https://raw.githubusercontent.com/trappuss/SSPTMM/main/docs/images/18-share-collection.png)

- **Share code** - one line of text that fits in a Discord message.
- **Shared folder** - a file in a folder you both sync; your friends' copies follow it.
- **Save as file...** - the collection as a file, once, to send as an attachment. Friends open it
  with **Add from file**.

When a friend's collection changes, a notice says exactly what was added or removed and offers
**Sync** or **Later**. A share code you copy is noticed when you switch to the app.

### Suggesting mods for a friend's collection

A collection a friend shared with you is theirs: your copy of it can't be changed. To suggest mods
for it:

1. Open their collection (Collections > Your Items) and press **Save to Collection**. That makes a
   copy of your own.
2. Add the mods you'd like to your copy - **Add to Collection** on any mod, or **Add mods** under
   **Manage in Collections**.
3. Press **Share with friends** on your copy and send them its code (or a file from **Save as file...**).

When they add it - **Add from code**, the clipboard notice, or **Add from file** - their SSPTMM sees
it is a copy of one of their collections and shows **Mods from a friend's copy**: each mod your
copy has and theirs doesn't, ticked.

- **Add to mine** puts the ticked mods in their collection. Nothing is taken out of it: mods your
  copy left out are only counted, and a mod you both have keeps their version.
- **Keep as its own collection** adds your copy as a separate collection instead, as before.
- Afterwards they share it again (**Share**, right there) so everyone gets the new mods. A
  collection kept in a shared folder is updated in the folder straight away, and friends following
  it are told.

Sending the same copy again only offers what their collection still doesn't have. Both of you need
SSPTMM 1.4.4 or later for a share code; a copy sent as a file works from older versions too, as
long as the one adding it has 1.4.4.

## Manage collections

![Manage](https://raw.githubusercontent.com/trappuss/SSPTMM/main/docs/images/08c-collection-manage.png)

Manage edits the collection you opened it from. New collections are made on the Collections tab
(**Create from installed mods**, **Add from code**, **Add from file**), and sending one is
**Share with friends**.

- **Preview** shows what applying the collection would install, update, enable and disable;
  **Apply** does it. Mods you [pinned](Subscribed-Items#pinned-mods) are never disabled.
- Per mod: where it applies (Server, Client, Headless), and remove.
- **Add mods**, **Refresh versions**, **Rename**, **Delete**.
- **Publish to this server** hands the list out to players joining your server through the Server
  Map mod (see [Tools](Tools)).

A copy of your SPT profiles is taken before a collection is applied - see
[Safety and backups](Safety-and-Backups).

## Collections or presets?

Both can set which mods are on. A [preset](Subscribed-Items#presets) only switches mods you already
have on and off: instant, offline, nothing downloaded. A collection names versions: applying it
downloads, updates and turns mods on, so it is what you share, or keep for a whole setup.

## A headless client in its own folder

From 1.4.8. SSPTMM works on one SPT folder at a time. When a Fika headless client lives in another folder,
name that folder in [Options](Options) > **What this machine is** > **Headless client folder**.

- **Applying a collection** then also copies the mods it marks **Headless** into that folder, and
  the status line says how many were copied, removed or already the same.
- **Copy to headless folder**, beside **Publish to this server**, does the same without applying -
  for the first time after naming the folder, or after updating mods on Subscribed items.

What is copied is each mod's game half: its folder or file in `BepInEx\plugins` and
`BepInEx\patchers` of your SPT install. Server mods stay with the server. A mod with no scope set
counts for everyone, the headless client included, so set the scope of the ones a headless client
shouldn't have (interface mods, for example) to players only.

- Nothing is downloaded: a mod that isn't installed and turned on in your SPT install is skipped.
- SSPTMM writes down what it copied, in `.ssptmm-headless.json` in the headless folder, and removes
  a mod from there again when the collection no longer marks it Headless. It never removes anything
  else - Fika's own headless plugin stays.
- A folder of the same name that was already there is moved to `.ssptmm-headless-replaced` in the
  headless folder, not deleted.
- The copy is refused while the game runs from that folder, and when its `BepInEx`, `plugins` or
  `patchers` folder is a link to another folder: SSPTMM doesn't write through links. Some installers
  set the headless folder up with links; those folders have to be real folders for this to work.

## A collection's page

- **Subscribe to all** installs the collection's mods. You see what will change first, with
  **Add Only** or **Overwrite My Subscriptions**.
- **Unsubscribe from all** sets the items aside (disables them) or removes them.
- **Update all**, there when any of its items you have installed has an update, updates them to the
  version for your SPT. The arrow beside it, or a right-click on it, lists them so you can update
  some and not others, as in [Subscribed items](Subscribed-Items).
- **Save to Collection** makes a copy under a new name.

## Public collections on sp-mod.com

**Browse ▾ > Collections** opens sp-mod.com's public lists in your browser. They are only on the
website: sp-mod.com's API doesn't have them, and its terms don't allow programs to collect them from its pages.

From 1.5.2, **[Workshop (Experimental)](Workshop#workshop-experimental) > Collections** shows that website inside
SSPTMM. You subscribe to a collection's mods there one at a time.

One you subscribed to in 1.5.0 or older stays under Your collections as it was then, with **View on
sp-mod.com** for what its author has changed since. Collections you favorited then are under
**Your Items ▾ > Favorites**.
