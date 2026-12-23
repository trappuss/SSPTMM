namespace TCFModManager.App.ViewModels;

/// <summary>A collection to show: one of this install's mod lists.</summary>
public sealed record CollectionRequest(Guid ListId);

// Shared, app-lifetime signal for showing a collection's Workshop page. MainWindow subscribes to
// Requested and shows WorkshopCollectionView.
public sealed class CollectionOverlayViewModel
{
    public event EventHandler<CollectionRequest>? Requested;

    public void Show(Guid listId) => Requested?.Invoke(this, new CollectionRequest(listId));
}
