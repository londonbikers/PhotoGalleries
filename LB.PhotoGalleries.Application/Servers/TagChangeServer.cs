using LB.PhotoGalleries.Models;
using LB.PhotoGalleries.Models.Enums;
using LB.PhotoGalleries.Models.Utilities;
using LB.PhotoGalleries.Shared;
using Microsoft.Azure.Cosmos;
using Serilog;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace LB.PhotoGalleries.Application.Servers;

/// <summary>
/// Renames, merges and deletes tags. A tag can be on tens of thousands of photos, so requests are saved to the database and
/// a background service (TagChangeService) works through them. One that's interrupted, e.g. by a deploy, carries on
/// afterwards, as the photos left to do are the ones that still have the old tag.
/// </summary>
public class TagChangeServer
{
    #region members
    private const int BatchSize = 100;
    private const int ConcurrentWrites = 4;

    // how many times in a row to try a batch that changes nothing before giving up
    private const int MaxAttempts = 6;

    /// <summary>
    /// The most request units to use a second. About half of what the databases share, to leave room for visitors.
    /// </summary>
    private const int MaxRequestUnitsPerSecond = 250;

    private readonly SemaphoreSlim _requested = new(0);
    #endregion

    #region constructors
    internal TagChangeServer()
    {
    }
    #endregion

    #region public methods
    /// <summary>
    /// Works out what renaming a tag to something would give, or null if the name can't be used. A new name that's an old
    /// name for another tag gives the current one, e.g. "bsb" for "british superbikes", unless it's an old name for the tag
    /// being renamed, which is someone changing it back.
    /// </summary>
    public static List<string> GetNewTags(string from, string newName)
    {
        var to = PhotoTags.Normalise(newName);
        if (to == null || to.Contains(',') || to == PhotoTags.Normalise(from))
            return null;

        var current = PhotoTags.Resolve(to);
        return current.Contains(PhotoTags.Normalise(from)) ? [to] : current;
    }

    /// <summary>
    /// Asks for a tag to be renamed, or merged into another if the new name is already in use.
    /// </summary>
    public async Task RenameAsync(string from, string newName, string userId)
    {
        var to = GetNewTags(from, newName) ?? throw new ArgumentException($"'{newName}' can't be used as the new name for '{from}'.", nameof(newName));
        await RequestAsync(TagChangeAction.Rename, from, to, userId);
    }

    /// <summary>
    /// Asks for a tag to be taken off every photo that has it. It isn't blocked, so photos can be given it again.
    /// </summary>
    public async Task DeleteAsync(string tag, string userId)
    {
        await RequestAsync(TagChangeAction.Delete, tag, [], userId);
    }

    /// <summary>
    /// Returns the latest changes, newest first.
    /// </summary>
    public async Task<List<TagChange>> GetLatestChangesAsync(int maxResults)
    {
        return await QueryChangesAsync(new QueryDefinition("SELECT TOP @max * FROM c ORDER BY c.Requested DESC").WithParameter("@max", maxResults));
    }

    /// <summary>
    /// Returns how many photos have a tag right now.
    /// </summary>
    public async Task<int> GetPhotoCountAsync(string tag)
    {
        var query = new QueryDefinition("SELECT VALUE COUNT(1) FROM i WHERE ARRAY_CONTAINS(i.Tags, @tag)").WithParameter("@tag", PhotoTags.Normalise(tag));
        return (await Server.QueryAsync<int>(Constants.ImagesContainerName, query)).Sum();
    }

    /// <summary>
    /// Works through the changes that haven't finished, oldest first.
    /// </summary>
    public async Task RunUnfinishedChangesAsync(CancellationToken cancellationToken)
    {
        var changes = await QueryChangesAsync(new QueryDefinition("SELECT * FROM c WHERE c.Status IN ('Waiting', 'Running') ORDER BY c.Requested"));
        foreach (var change in changes)
            await RunAsync(change, cancellationToken);
    }

    /// <summary>
    /// Waits until a change is asked for.
    /// </summary>
    public Task WaitForRequestAsync(CancellationToken cancellationToken) => _requested.WaitAsync(cancellationToken);

    /// <summary>
    /// Returns a photo's tags after a change. The new tag takes the old one's place, unless the photo already has it.
    /// </summary>
    public static List<string> GetChangedTags(IEnumerable<string> tags, TagChange change)
    {
        return tags.SelectMany(t => t == change.From ? change.To : [t]).Distinct().ToList();
    }
    #endregion

    #region internal methods
    /// <summary>
    /// Has PhotoTags use the renames made so far.
    /// </summary>
    internal async Task LoadRenamesAsync()
    {
        PhotoTags.SetRenames(await QueryChangesAsync(new QueryDefinition("SELECT * FROM c WHERE c.Action = 'Rename' ORDER BY c.Requested")));
    }
    #endregion

    #region private methods
    private static Container GetContainer() => Server.Instance.Database.GetContainer(Constants.TagChangesContainerName);

    private async Task RequestAsync(TagChangeAction action, string from, List<string> to, string userId)
    {
        var change = new TagChange
        {
            Id = Utilities.GenerateId(),
            Action = action,
            Status = TagChangeStatus.Waiting,
            From = PhotoTags.Normalise(from) ?? throw new ArgumentNullException(nameof(from)),
            To = to,
            Requested = DateTime.UtcNow,
            RequestedByUserId = userId
        };

        await GetContainer().CreateItemAsync(change, new PartitionKey(change.PartitionKey));
        Log.Information("TagChangeServer: {Action} of tag '{From}' to {To} requested by {UserId}", action, change.From, to, userId);

        // from now on the old name becomes the new one wherever it's added, so photos aren't given it while this runs
        if (action == TagChangeAction.Rename)
            await LoadRenamesAsync();

        _requested.Release();
    }

    private static async Task<List<TagChange>> QueryChangesAsync(QueryDefinition query)
    {
        var options = new QueryRequestOptions { PartitionKey = new PartitionKey(TagChange.ChangesPartitionKey) };
        using var iterator = GetContainer().GetItemQueryIterator<TagChange>(query, requestOptions: options);
        var changes = new List<TagChange>();
        while (iterator.HasMoreResults)
            changes.AddRange(await iterator.ReadNextAsync());

        return changes;
    }

    private static async Task RunAsync(TagChange change, CancellationToken cancellationToken)
    {
        var attempts = 0;
        var started = false;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var timer = Stopwatch.StartNew();
            double charge = 0;
            var changed = 0;
            try
            {
                if (!started)
                {
                    // if it's carrying on after being interrupted, some photos may have been changed but not counted
                    var remaining = await Server.Instance.TagChanges.GetPhotoCountAsync(change.From);
                    change.TotalPhotos ??= remaining;
                    change.ChangedPhotos = Math.Max(change.ChangedPhotos, change.TotalPhotos.Value - remaining);
                    change.Status = TagChangeStatus.Running;
                    await SaveAsync(change);
                    started = true;
                }

                var (photos, queryCharge) = await GetNextPhotosAsync(change.From);
                charge += queryCharge;
                if (photos.Count == 0)
                {
                    change.Status = TagChangeStatus.Done;
                    change.Finished = DateTime.UtcNow;
                    await SaveAsync(change);
                    Log.Information("TagChangeServer: Finished {Action} of tag '{From}' on {Count} photos", change.Action, change.From, change.ChangedPhotos);
                    return;
                }

                // keep a record of what the photos had before touching them
                var record = new TagChangePhotos { Id = Utilities.GenerateId(), PartitionKey = change.Id, Photos = photos };
                charge += (await GetContainer().CreateItemAsync(record, new PartitionKey(record.PartitionKey), new ItemRequestOptions { EnableContentResponseOnWrite = false })).RequestCharge;

                var (changedPhotos, writeCharge) = await ChangePhotosAsync(photos, change);
                charge += writeCharge;
                changed = changedPhotos.Count;
                Server.Instance.Tags.UpdateStats(change, changedPhotos);
                change.ChangedPhotos += changed;
                await SaveAsync(change);
            }
            catch (CosmosException e)
            {
                Log.Warning(e, "TagChangeServer: Problem with the {Action} of tag '{From}', attempt {Attempt}", change.Action, change.From, attempts + 1);
            }

            attempts = changed > 0 ? 0 : attempts + 1;
            if (attempts >= MaxAttempts)
            {
                Log.Error("TagChangeServer: Giving up on the {Action} of tag '{From}' after {Count} photos", change.Action, change.From, change.ChangedPhotos);
                change.Status = TagChangeStatus.Failed;
                change.Finished = DateTime.UtcNow;
                await SaveAsync(change);
                return;
            }

            // stay under the request unit limit, and wait longer each time something's wrong
            var wait = TimeSpan.FromSeconds(charge / MaxRequestUnitsPerSecond) - timer.Elapsed + TimeSpan.FromSeconds(attempts * 2);
            if (wait > TimeSpan.Zero)
                await Task.Delay(wait, cancellationToken);
        }
    }

    private static async Task SaveAsync(TagChange change)
    {
        await GetContainer().ReplaceItemAsync(change, change.Id, new PartitionKey(change.PartitionKey));
    }

    private static async Task<(List<TagChangePhoto> Photos, double Charge)> GetNextPhotosAsync(string tag)
    {
        var query = new QueryDefinition("SELECT TOP @max i.id, i.GalleryId, i.Tags, i._etag FROM i WHERE ARRAY_CONTAINS(i.Tags, @tag)")
            .WithParameter("@max", BatchSize)
            .WithParameter("@tag", tag);
        using var iterator = Server.Instance.Database.GetContainer(Constants.ImagesContainerName).GetItemQueryIterator<TagChangePhoto>(query);
        var photos = new List<TagChangePhoto>();
        double charge = 0;
        while (iterator.HasMoreResults)
        {
            var response = await iterator.ReadNextAsync();
            charge += response.RequestCharge;
            photos.AddRange(response);
        }

        return (photos, charge);
    }

    /// <summary>
    /// Changes some photos' tags. Only the tags are written, so anything else changed at the same time is kept, and photos
    /// that have changed since they were read are left for the next batch. Returns the photos that were changed.
    /// </summary>
    private static async Task<(List<TagChangePhoto> Photos, double Charge)> ChangePhotosAsync(List<TagChangePhoto> photos, TagChange change)
    {
        var container = Server.Instance.Database.GetContainer(Constants.ImagesContainerName);
        var changed = new ConcurrentBag<(TagChangePhoto Photo, double Charge)>();

        // not cancelled by a shutdown: a batch only takes a few seconds, and this way the count of changed photos stays right
        await Parallel.ForEachAsync(photos, new ParallelOptions { MaxDegreeOfParallelism = ConcurrentWrites }, async (photo, _) =>
        {
            try
            {
                var response = await container.PatchItemAsync<Image>(photo.Id, new PartitionKey(photo.GalleryId),
                    [PatchOperation.Set("/Tags", GetChangedTags(photo.Tags, change))],
                    new PatchItemRequestOptions { IfMatchEtag = photo.ETag, EnableContentResponseOnWrite = false });
                changed.Add((photo, response.RequestCharge));
            }
            catch (CosmosException e) when (e.StatusCode is HttpStatusCode.PreconditionFailed or HttpStatusCode.NotFound or HttpStatusCode.TooManyRequests)
            {
                // edited or deleted since it was read, or the database is busy. if it still has the tag, the next batch has it
            }
        });

        return (changed.Select(c => c.Photo).ToList(), changed.Sum(c => c.Charge));
    }
    #endregion
}
