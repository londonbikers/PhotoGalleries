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
            // already a favourite
        }
    }

    /// <summary>
    /// Removes a photo from a user's favourites. Removing one that isn't a favourite does nothing.
    /// </summary>
    public async Task RemoveFavouriteAsync(string userId, string imageId)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);
        ArgumentException.ThrowIfNullOrEmpty(imageId);

        try
        {
            var response = await GetContainer().DeleteItemAsync<Favourite>(imageId, new PartitionKey(userId));
            Log.Debug($"FavouriteServer.RemoveFavouriteAsync: Request charge: {response.RequestCharge}");
        }
        catch (CosmosException e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            // wasn't a favourite
        }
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

            Log.Information($"FavouriteServer.GetFavouriteImagesAsync: Removing favourite of a deleted image. User {userId}, image {pageIds[i].Id}");
            await RemoveFavouriteAsync(userId, pageIds[i].Id);
            result.TotalResults--;
        }

        return result;
    }

    /// <summary>
    /// Deletes all of a user's favourites, for when the user is deleted.
    /// </summary>
    public async Task DeleteUserFavouritesAsync(string userId)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);

        var ids = await GetIdsAsync(userId, "SELECT c.id AS Id, c.UserId AS PartitionKey FROM c");
        foreach (var id in ids)
            await RemoveFavouriteAsync(userId, id.Id);

        Log.Information($"FavouriteServer.DeleteUserFavouritesAsync: Deleted {ids.Count} favourites for user {userId}");
    }
    #endregion

    #region private methods
    private static Container GetContainer() => Server.Instance.Database.GetContainer(Constants.FavouritesContainerName);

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
