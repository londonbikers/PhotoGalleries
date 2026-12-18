using LB.PhotoGalleries.Models;
using LB.PhotoGalleries.Models.Enums;
using LB.PhotoGalleries.Models.Utilities;
using Microsoft.Azure.Cosmos;
using Serilog;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;

namespace LB.PhotoGalleries.Application.Servers;

/// <summary>
/// Photos users have saved to their favourites. Each favourite is its own small document in a container partitioned by
/// user, so nothing about images or users changes when someone saves a photo.
/// </summary>
public class FavouriteServer
{
    #region constructors
    internal FavouriteServer()
    {
    }
    #endregion

    #region public methods
    /// <summary>
    /// Saves a photo to a user's favourites. Saving one that's already a favourite keeps its original date saved.
    /// </summary>
    public async Task AddFavouriteAsync(string userId, Image image)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);
        ArgumentNullException.ThrowIfNull(image);

        var favourite = new Favourite
        {
            Id = image.Id,
            UserId = userId,
            GalleryId = image.GalleryId,
            Added = DateTime.UtcNow,
            Taken = image.Metadata?.TakenDate ?? image.Created
        };

        try
        {
            var response = await GetContainer().CreateItemAsync(favourite, new PartitionKey(userId));
            Log.Debug($"FavouriteServer.AddFavouriteAsync: Request charge: {response.RequestCharge}");
        }
        catch (CosmosException e) when (e.StatusCode == HttpStatusCode.Conflict)
        {
            // already a favourite, so nothing happened worth recording
            return;
        }

        await RecordActivityAsync(userId, image.Id, image.GalleryId, FavouriteAction.Saved);
    }

    /// <summary>
    /// Removes a photo from a user's favourites, when the user asks to. Removing one that isn't a favourite does nothing.
    /// </summary>
    public async Task RemoveFavouriteAsync(string userId, string imageId)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);
        ArgumentException.ThrowIfNullOrEmpty(imageId);

        // read it first for the gallery id, which the activity record needs to find the photo again
        Favourite favourite;
        try
        {
            var response = await GetContainer().ReadItemAsync<Favourite>(imageId, new PartitionKey(userId));
            favourite = response.Resource;
        }
        catch (CosmosException e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            // wasn't a favourite
            return;
        }

        if (await DeleteFavouriteAsync(userId, imageId))
            await RecordActivityAsync(userId, imageId, favourite.GalleryId, FavouriteAction.Removed);
    }

    public async Task<bool> IsFavouriteAsync(string userId, string imageId)
    {
        if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(imageId))
            return false;

        using var response = await GetContainer().ReadItemStreamAsync(imageId, new PartitionKey(userId));
        return response.IsSuccessStatusCode;
    }

    /// <summary>
    /// Returns how many users have saved a photo to their favourites. Favourites are partitioned by user, so this looks
    /// across all of them, but it only reads the index for the photo's id.
    /// </summary>
    public async Task<int> GetFavouriteCountAsync(string imageId)
    {
        if (string.IsNullOrEmpty(imageId))
            return 0;

        var query = new QueryDefinition("SELECT VALUE COUNT(1) FROM c WHERE c.id = @imageId").WithParameter("@imageId", imageId);
        using var iterator = GetContainer().GetItemQueryIterator<int>(query);
        var count = 0;
        double charge = 0;
        while (iterator.HasMoreResults)
        {
            var response = await iterator.ReadNextAsync();
            charge += response.RequestCharge;
            count += response.Sum();
        }

        Log.Debug($"FavouriteServer.GetFavouriteCountAsync: {count} for image {imageId}. Request charge: {charge}");
        return count;
    }

    /// <summary>
    /// Returns how many photos a user has saved to their favourites.
    /// </summary>
    public async Task<int> GetUserFavouriteCountAsync(string userId)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);
        return await CountAsync(GetContainer(), new QueryDefinition("SELECT VALUE COUNT(1) FROM c"), userId);
    }

    /// <summary>
    /// Returns how many favourites there are across all users.
    /// </summary>
    public async Task<int> GetTotalFavouriteCountAsync()
    {
        return await CountAsync(GetContainer(), new QueryDefinition("SELECT VALUE COUNT(1) FROM c"));
    }

    /// <summary>
    /// Returns the photos saved by the most users, most first.
    /// </summary>
    public async Task<List<FavouriteCount>> GetMostFavouritedAsync(int maxResults)
    {
        // grouping can't be combined with ORDER BY, so this brings back a row for every favourited photo and sorts them
        // here. that's fine while favourites number in the thousands
        var query = new QueryDefinition("SELECT c.id AS ImageId, c.GalleryId AS GalleryId, COUNT(1) AS Count FROM c GROUP BY c.id, c.GalleryId");
        var counts = new List<FavouriteCount>();
        double charge = 0;
        using var iterator = GetContainer().GetItemQueryIterator<FavouriteCount>(query);
        while (iterator.HasMoreResults)
        {
            var response = await iterator.ReadNextAsync();
            charge += response.RequestCharge;
            counts.AddRange(response);
        }

        Log.Debug($"FavouriteServer.GetMostFavouritedAsync: {counts.Count} favourited photos. Request charge: {charge}");
        return counts.OrderByDescending(c => c.Count).ThenBy(c => c.ImageId).Take(maxResults).ToList();
    }

    /// <summary>
    /// Returns a page of favourites activity, newest first, optionally only one kind of action or one user's.
    /// </summary>
    public async Task<PagedResultSet<FavouriteActivity>> GetActivityAsync(FavouriteAction? action, string userId, int page, int pageSize)
    {
        var conditions = new List<string>();
        if (action.HasValue)
            conditions.Add("c.Action = @action");
        if (!string.IsNullOrEmpty(userId))
            conditions.Add("c.UserId = @userId");
        var where = conditions.Count > 0 ? " WHERE " + string.Join(" AND ", conditions) : string.Empty;

        QueryDefinition Query(string text)
        {
            var query = new QueryDefinition(text);
            if (action.HasValue)
                query.WithParameter("@action", action.Value.ToString());
            if (!string.IsNullOrEmpty(userId))
                query.WithParameter("@userId", userId);
            return query;
        }

        var result = new PagedResultSet<FavouriteActivity> { PageSize = pageSize, CurrentPage = 1 };
        result.TotalResults = await CountAsync(GetActivityContainer(), Query("SELECT VALUE COUNT(1) FROM c" + where), userId);
        if (result.TotalResults == 0)
            return result;

        // don't let admins ask for a page that doesn't exist
        result.CurrentPage = Math.Clamp(page, 1, result.TotalPages);
        var pageQuery = Query($"SELECT * FROM c{where} ORDER BY c.Created DESC OFFSET @offset LIMIT @limit")
            .WithParameter("@offset", (result.CurrentPage - 1) * pageSize)
            .WithParameter("@limit", pageSize);

        double charge = 0;
        using var iterator = GetActivityContainer().GetItemQueryIterator<FavouriteActivity>(pageQuery, requestOptions: GetRequestOptions(userId));
        while (iterator.HasMoreResults)
        {
            var response = await iterator.ReadNextAsync();
            charge += response.RequestCharge;
            result.Results.AddRange(response);
        }

        Log.Debug($"FavouriteServer.GetActivityAsync: Found {result.Results.Count} of {result.TotalResults}. Request charge: {charge}");
        return result;
    }

    /// <summary>
    /// Returns how many times photos have been saved or removed since a given time.
    /// </summary>
    public async Task<int> GetActivityCountSinceAsync(FavouriteAction action, DateTime since)
    {
        // dates are stored as text, which compares correctly in this format
        var query = new QueryDefinition("SELECT VALUE COUNT(1) FROM c WHERE c.Action = @action AND c.Created >= @since")
            .WithParameter("@action", action.ToString())
            .WithParameter("@since", since.ToUniversalTime().ToString(Constants.CosmosDbDateTimeFormatString));
        return await CountAsync(GetActivityContainer(), query);
    }

    /// <summary>
    /// Returns a page of a user's favourite photos, newest first by date saved or date taken. Photos that have been deleted
    /// since they were saved are removed from the user's favourites as they're found.
    /// </summary>
    public async Task<PagedResultSet<Image>> GetFavouriteImagesAsync(string userId, FavouriteSortBy sortBy, int page, int pageSize)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);

        // one field each: ordering by two would need a composite index
        var orderBy = sortBy == FavouriteSortBy.DateTaken ? "c.Taken DESC" : "c.Added DESC";
        var ids = await GetIdsAsync(userId, $"SELECT c.id AS Id, c.GalleryId AS PartitionKey FROM c ORDER BY {orderBy}");

        var result = new PagedResultSet<Image> { PageSize = pageSize, TotalResults = ids.Count, CurrentPage = 1 };
        if (ids.Count == 0)
            return result;

        // don't let users ask for a page that doesn't exist
        result.CurrentPage = Math.Clamp(page, 1, result.TotalPages);
        var pageIds = ids.Skip((result.CurrentPage - 1) * pageSize).Take(pageSize).ToList();
        var images = await Task.WhenAll(pageIds.Select(id => Server.Instance.Images.GetImageAsync(id.PartitionKey, id.Id)));

        for (var i = 0; i < pageIds.Count; i++)
        {
            if (images[i] != null)
            {
                result.Results.Add(images[i]);
                continue;
            }

            // the user didn't remove this, so it isn't recorded as activity
            Log.Information($"FavouriteServer.GetFavouriteImagesAsync: Removing favourite of a deleted image. User {userId}, image {pageIds[i].Id}");
            await DeleteFavouriteAsync(userId, pageIds[i].Id);
            result.TotalResults--;
        }

        return result;
    }

    /// <summary>
    /// Deletes all of a user's favourites and their favourites activity, for when the user is deleted.
    /// </summary>
    public async Task DeleteUserFavouritesAsync(string userId)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);

        var ids = await GetIdsAsync(userId, "SELECT c.id AS Id, c.UserId AS PartitionKey FROM c");
        foreach (var id in ids)
            await DeleteFavouriteAsync(userId, id.Id);

        var activityIds = new List<string>();
        using (var iterator = GetActivityContainer().GetItemQueryIterator<string>(new QueryDefinition("SELECT VALUE c.id FROM c"), requestOptions: GetRequestOptions(userId)))
        {
            while (iterator.HasMoreResults)
                activityIds.AddRange(await iterator.ReadNextAsync());
        }

        foreach (var activityId in activityIds)
        {
            try
            {
                await GetActivityContainer().DeleteItemAsync<FavouriteActivity>(activityId, new PartitionKey(userId));
            }
            catch (CosmosException e) when (e.StatusCode == HttpStatusCode.NotFound)
            {
                // already gone
            }
        }

        Log.Information($"FavouriteServer.DeleteUserFavouritesAsync: Deleted {ids.Count} favourites and {activityIds.Count} activity records for user {userId}");
    }
    #endregion

    #region private methods
    private static Container GetContainer() => Server.Instance.Database.GetContainer(Constants.FavouritesContainerName);

    private static Container GetActivityContainer() => Server.Instance.Database.GetContainer(Constants.FavouriteActivityContainerName);

    /// <summary>
    /// Keeps a query within a user's partition when it's about one user, otherwise it looks across all of them.
    /// </summary>
    private static QueryRequestOptions GetRequestOptions(string userId) =>
        string.IsNullOrEmpty(userId) ? null : new QueryRequestOptions { PartitionKey = new PartitionKey(userId) };

    /// <summary>
    /// Deletes a favourite without recording it as activity. Returns whether there was one to delete.
    /// </summary>
    private static async Task<bool> DeleteFavouriteAsync(string userId, string imageId)
    {
        try
        {
            var response = await GetContainer().DeleteItemAsync<Favourite>(imageId, new PartitionKey(userId));
            Log.Debug($"FavouriteServer.DeleteFavouriteAsync: Request charge: {response.RequestCharge}");
            return true;
        }
        catch (CosmosException e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }
    }

    /// <summary>
    /// Records a save or removal for the admin activity list. A failure here is logged rather than thrown, as the
    /// favourite itself has already been saved or removed.
    /// </summary>
    private static async Task RecordActivityAsync(string userId, string imageId, string galleryId, FavouriteAction action)
    {
        var activity = new FavouriteActivity
        {
            Id = Guid.NewGuid().ToString(),
            UserId = userId,
            ImageId = imageId,
            GalleryId = galleryId,
            Action = action,
            Created = DateTime.UtcNow
        };

        try
        {
            var response = await GetActivityContainer().CreateItemAsync(activity, new PartitionKey(userId));
            Log.Debug($"FavouriteServer.RecordActivityAsync: Request charge: {response.RequestCharge}");
        }
        catch (Exception e)
        {
            Log.Error(e, $"FavouriteServer.RecordActivityAsync: Couldn't record {action} of image {imageId} by user {userId}");
        }
    }

    private static async Task<int> CountAsync(Container container, QueryDefinition query, string userId = null)
    {
        var count = 0;
        double charge = 0;
        using var iterator = container.GetItemQueryIterator<int>(query, requestOptions: GetRequestOptions(userId));
        while (iterator.HasMoreResults)
        {
            var response = await iterator.ReadNextAsync();
            charge += response.RequestCharge;
            count += response.Sum();
        }

        Log.Debug($"FavouriteServer.CountAsync: {count}. Request charge: {charge}");
        return count;
    }

    /// <summary>
    /// Runs a query within a user's own partition.
    /// </summary>
    private static async Task<List<DatabaseId>> GetIdsAsync(string userId, string query)
    {
        var ids = new List<DatabaseId>();
        double charge = 0;
        using var iterator = GetContainer().GetItemQueryIterator<DatabaseId>(new QueryDefinition(query), requestOptions: new QueryRequestOptions { PartitionKey = new PartitionKey(userId) });
        while (iterator.HasMoreResults)
        {
            var response = await iterator.ReadNextAsync();
            charge += response.RequestCharge;
            ids.AddRange(response);
        }

        Log.Debug($"FavouriteServer.GetIdsAsync: Found {ids.Count}. Request charge: {charge}");
        return ids;
    }
    #endregion
}
