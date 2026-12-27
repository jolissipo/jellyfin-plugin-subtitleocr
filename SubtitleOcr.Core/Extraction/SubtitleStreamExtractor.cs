using System.Diagnostics;
using System.Globalization;


namespace SubtitleOcr.Core.Extraction;

/// <summary>FFmpeg maps each selected subtitle to raw data and a shared packet timing index.
/// Only one full input pass is needed. Older builds without framecrc use the legacy index.</summary>
public sealed class SubtitleStreamExtractor : IDisposable
{
    private readonly string _directory;
    private readonly Dictionary<int, List<PacketRecord>> _index;

    private SubtitleStreamExtractor(string directory, Dictionary<int, List<PacketRecord>> index)
    {
        _directory = directory;
        _index = index;
    }

    /// <summary>Stream indexes that yielded packets.</summary>
    public IEnumerable<int> StreamIndexes => _index.Keys;

    public static async Task<SubtitleStreamExtractor> ExtractAsync(
        string ffprobePath,
        string ffmpegPath,
        string mediaPath,
        string tempFolder,
        IReadOnlyList<int> streamIndexes,
        CancellationToken cancellationToken)
    {
        var directory = Path.Combine(tempFolder, "subtitleocr-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        if (streamIndexes.Count == 0)
        {
            return new SubtitleStreamExtractor(directory, new Dictionary<int, List<PacketRecord>>());
        }

        try
        {
            var args = new List<string> { "-v", "error", "-nostdin", "-y", "-copyts", "-i", mediaPath };
            foreach (var n in streamIndexes)
            {
                args.AddRange(["-map", $"0:{n}", "-c", "copy", "-f", "data", PayloadPath(directory, n)]);
            }

            var combined = new List<string>(args);
            foreach (var n in streamIndexes) combined.AddRange(["-map", $"0:{n}"]);
            combined.AddRange(["-c", "copy", "-f", "framecrc", "pipe:1"]);
            Dictionary<int, List<PacketRecord>> index;
            try
            {
                var raw = await RunAsync(ffmpegPath, combined, cancellationToken).ConfigureAwait(false);
                index = ParseFrameIndex(raw, streamIndexes);
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("framecrc", StringComparison.OrdinalIgnoreCase))
            {
                await RunAsync(ffmpegPath, args, cancellationToken).ConfigureAwait(false);
                index = await ReadIndexAsync(ffprobePath, mediaPath, streamIndexes, cancellationToken).ConfigureAwait(false);
            }
            return new SubtitleStreamExtractor(directory, index);
        }
        catch
        {
            try { Directory.Delete(directory, true); } catch (IOException) { }
            throw;
        }
    }

    private static Dictionary<int, List<PacketRecord>> ParseFrameIndex(string text, IReadOnlyList<int> streamIndexes)
    {
        var index = new Dictionary<int, List<PacketRecord>>();
        var units = new Dictionary<int, double>();
        using var lines = new StringReader(text);
        while (lines.ReadLine() is { } line)
        {
            if (line.StartsWith("#tb ", StringComparison.Ordinal))
            {
                var parts = line[4..].Split(':','/');
                if (parts.Length != 3) throw new InvalidDataException("Invalid FFmpeg time base");
                units[int.Parse(parts[0], CultureInfo.InvariantCulture)] =
                    double.Parse(parts[1], CultureInfo.InvariantCulture) / double.Parse(parts[2], CultureInfo.InvariantCulture);
                continue;
            }
            if (line.Length == 0 || line[0] == '#') continue;
            var fields = line.Split(',');
            if (fields.Length < 6) throw new InvalidDataException("Invalid FFmpeg packet header");
            int slot = int.Parse(fields[0], CultureInfo.InvariantCulture);
            int key = streamIndexes[slot];
            long pts = long.Parse(fields[2], CultureInfo.InvariantCulture);
            long duration = long.Parse(fields[3], CultureInfo.InvariantCulture);
            int size = int.Parse(fields[4], CultureInfo.InvariantCulture);
            if (!index.TryGetValue(key, out var list)) index[key] = list = new();
            list.Add(new PacketRecord(TimeSpan.FromSeconds(pts * units[slot]),
                duration > 0 ? TimeSpan.FromSeconds(duration * units[slot]) : null, size));
        }
        return index;
    }

    /// <summary>The stream's packets, sliced out of its payload by the indexed sizes.</summary>
    public List<SubtitlePacket> Read(int streamIndex)
    {
        if (!_index.TryGetValue(streamIndex, out var records))
        {
            return new List<SubtitlePacket>();
        }

        using var file = File.OpenRead(PayloadPath(_directory, streamIndex));
        if (file.Length != records.Sum(x => (long)x.Size))
            throw new InvalidDataException("Subtitle payload and timing index have different sizes");
        var packets = new List<SubtitlePacket>(records.Count);
        foreach (var record in records)
        {
            var data = new byte[record.Size];
            file.ReadExactly(data);
            packets.Add(new SubtitlePacket { Data = data, Pts = record.Pts, Duration = record.Duration });
        }
        return packets;
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }
        catch (IOException)
        {
            // A payload still held open is worth leaking to a temp sweep, not worth failing a run over.
        }
    }

    private static string PayloadPath(string directory, int streamIndex) =>
        Path.Combine(directory, streamIndex.ToString(CultureInfo.InvariantCulture) + ".bin");

    /// <summary>csv=p=0 prints the requested fields in order: stream_index,pts_time,duration_time,size.</summary>
    private static async Task<Dictionary<int, List<PacketRecord>>> ReadIndexAsync(
        string ffprobePath, string mediaPath, IReadOnlyList<int> streamIndexes, CancellationToken cancellationToken)
    {
        var wanted = new HashSet<int>(streamIndexes);
        var csv = await RunAsync(
            ffprobePath,
            ["-v","error","-select_streams","s","-show_entries","packet=stream_index,pts_time,duration_time,size","-of","csv=p=0",mediaPath],
            cancellationToken).ConfigureAwait(false);

        var index = new Dictionary<int, List<PacketRecord>>();
        foreach (var line in csv.Split('\n'))
        {
            var fields = line.Trim().Split(',');
            if (fields.Length < 4 ||
                !int.TryParse(fields[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var streamIndex) ||
                !wanted.Contains(streamIndex) ||
                !int.TryParse(fields[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var size))
            {
                continue;
            }

            if (!index.TryGetValue(streamIndex, out var records))
            {
                records = new List<PacketRecord>();
                index[streamIndex] = records;
            }

            records.Add(new PacketRecord(ParseSeconds(fields[1]) ?? TimeSpan.Zero, ParseSeconds(fields[2]), size));
        }

        return index;
    }

    private static TimeSpan? ParseSeconds(string value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
            ? TimeSpan.FromSeconds(seconds)
            : null;

    private static async Task<string> RunAsync(string fileName, IEnumerable<string> arguments, CancellationToken cancellationToken)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,

                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            },
        };

        foreach (var arg in arguments) process.StartInfo.ArgumentList.Add(arg);
        process.Start();
        using var stop = cancellationToken.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { }
        });

        // Drain both pipes concurrently: awaiting one while the other fills its buffer deadlocks the child.
        var stdout = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderr = process.StandardError.ReadToEndAsync(cancellationToken);
        await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"{Path.GetFileName(fileName)} exited {process.ExitCode}: {(await stderr.ConfigureAwait(false)).Trim()}");
        }

        return await stdout.ConfigureAwait(false);
    }

    private readonly record struct PacketRecord(TimeSpan Pts, TimeSpan? Duration, int Size);
}
