using System.Collections.Concurrent;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.SubtitleOcr.Configuration;
using Jellyfin.Plugin.SubtitleOcr.Pipeline;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.SubtitleOcr;

/// <summary>Event handlers only record the last version. Disk access happens on the worker.</summary>
public sealed class AutomaticOcr(ILibraryManager library, SubtitleOcrPipeline pipeline,
    SubtitleReprocessor processor, ILogger<AutomaticOcr> log) : BackgroundService
{
    private sealed record VersionStamp(string Path, long Ticks, long? Size);
    private sealed record Job(bool Added, DateTime Due, int Attempt = 0, VersionStamp? Sample = null);
    private readonly ConcurrentDictionary<Guid, VersionStamp> _known = new();
    private readonly ConcurrentDictionary<Guid, Job> _pending = new();

    private static VersionStamp Stamp(BaseItem item) => new(item.Path!, item.DateModified.Ticks, item.Size);
    private static bool Enabled(PluginConfiguration c, bool added, string path) =>
        (added ? c.AutoOnAdd : c.AutoOnReplace)
        && (string.IsNullOrWhiteSpace(c.OnlyMediaPath) || c.OnlyMediaPath == path);

    private void Added(object? sender, ItemChangeEventArgs e) => Observe(e.Item, true);
    private void Updated(object? sender, ItemChangeEventArgs e) => Observe(e.Item, false);
    private void Removed(object? sender, ItemChangeEventArgs e)
    {
        _known.TryRemove(e.Item.Id, out _);
        _pending.TryRemove(e.Item.Id, out _);
    }

    private void Observe(BaseItem item, bool added)
    {
        if (item.GetBaseItemKind() is not (BaseItemKind.Movie or BaseItemKind.Episode)
            || string.IsNullOrEmpty(item.Path) || !Path.IsPathFullyQualified(item.Path)) return;
        var stamp = Stamp(item);
        _known.TryGetValue(item.Id, out var previous);
        _known[item.Id] = stamp;
        if (!added && (previous is null || previous == stamp)) return;
        var config = Plugin.Instance?.Configuration;
        if (_pending.TryGetValue(item.Id, out var old) && old.Added) added = true;
        if (config is null || !Enabled(config, added, item.Path)) return;
        _pending[item.Id] = new Job(added, DateTime.UtcNow.AddSeconds(Math.Clamp(config.DelaySeconds, 5, 3600)));
        log.LogInformation("Subtitle OCR queued {Path}", item.Path);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        library.ItemAdded += Added;
        library.ItemUpdated += Updated;
        library.ItemRemoved += Removed;
        try
        {
            bool initialized = false;
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                if (Plugin.Instance is not { } plugin) continue;
                try
                {
                    var config = plugin.Configuration;
                    if (!initialized && config.AutoOnReplace)
                    {
                        foreach (var item in library.GetItemList(new InternalItemsQuery
                        {
                            IncludeItemTypes = [BaseItemKind.Movie, BaseItemKind.Episode],
                            IsVirtualItem = false, Recursive = true,
                        }))
                            if (item.Path != null) _known.TryAdd(item.Id, Stamp(item));
                        initialized = true;
                    }

                    if (_pending.IsEmpty) continue;
                    var batch = _pending.Where(x => x.Value.Due <= DateTime.UtcNow)
                        .OrderBy(x => x.Value.Due).Take(Math.Clamp(config.AutoConcurrency, 1, 3)).ToArray();
                    if (batch.Length == 0) continue;
                    using var run = pipeline.TryBeginRun();
                    if (run == null) continue;
                    var store = new ExtractionLog(plugin.ExtractionLogPath, log);
                    var records = store.Load();
                    var updates = await Task.WhenAll(batch.Select(pair =>
                        ProcessAsync(pair, plugin, records, stoppingToken))).ConfigureAwait(false);
                    var written = updates.SelectMany(x => x).ToList();
                    if (written.Count == 0) continue;
                    var paths = written.Select(x => x.SrtPath).ToHashSet(StringComparer.Ordinal);
                    records.RemoveAll(x => paths.Contains(x.SrtPath));
                    records.AddRange(written);
                    store.Save(records);
                    foreach (var id in written.Select(x => x.ItemId).Distinct()) processor.QueueRefresh(id);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    log.LogError(ex, "Subtitle OCR automatic queue: {Message}", ex.Message);
                }
            }
        }
        finally
        {
            library.ItemAdded -= Added;
            library.ItemUpdated -= Updated;
            library.ItemRemoved -= Removed;
        }
    }

    private async Task<List<ExtractionRecord>> ProcessAsync(KeyValuePair<Guid, Job> pair, Plugin plugin,
        List<ExtractionRecord> records, CancellationToken token)
    {
        var (id, job) = pair;
        var config = plugin.Configuration;
        if (!_pending.TryRemove(pair)) return [];
        try
        {
            var item = library.GetItemById(id);
            if (item?.Path is not { } path || !Enabled(config, job.Added, path)) return [];
            var file = new FileInfo(path);
            if (!file.Exists || file.Length == 0) throw new IOException("Media unavailable or empty");
            var sample = new VersionStamp(path, file.LastWriteTimeUtc.Ticks, file.Length);
            if (job.Sample != sample)
            {
                _pending.TryAdd(id, job with { Sample = sample, Due = DateTime.UtcNow.AddSeconds(3) });
                return [];
            }

            var previous = records.FindAll(x => x.ItemId == id);
            var updated = new List<ExtractionRecord>();
            await processor.ReOcrAsync(plugin, config, item, previous, updated, token,
                automatic: true, replacement: !job.Added).ConfigureAwait(false);
            return updated.Except(previous).ToList();
        }
        catch (Exception ex) when (!token.IsCancellationRequested)
        {
            var retry = job.Attempt < Math.Clamp(config.RetryCount, 0, 5)
                && ex is IOException or InvalidOperationException or TimeoutException;
            if (retry) _pending.TryAdd(id, new Job(job.Added,
                DateTime.UtcNow.AddSeconds(30 * (1 << job.Attempt)), job.Attempt + 1));
            log.LogWarning(ex, "Subtitle OCR automatic failure for {Item}: {Message}, retry: {Retry}", id, ex.Message, retry);
            return [];
        }
    }
}
