using LB.PhotoGalleries.Application;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace LB.PhotoGalleries.Services;

/// <summary>
/// Renames, merges and deletes tags across the photos that have them, in the background. Starts with any that a restart
/// interrupted, then waits for new ones from the admin pages.
/// </summary>
public class TagChangeService(ILogger<TagChangeService> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Server.Instance.TagChanges.RunUnfinishedChangesAsync(stoppingToken);
                await Server.Instance.TagChanges.WaitForRequestAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // the host is shutting down. anything unfinished carries on when it starts again
            }
            catch (Exception e)
            {
                // an exception that leaves here would stop the whole site
                log.LogError(e, "TagChangeService: Couldn't run the tag changes, trying again in a minute");
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken).ContinueWith(_ => { }, CancellationToken.None);
            }
        }
    }
}
