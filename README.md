# Subtitle OCR for Jellyfin 12.4

Experimental fork of [IDisposable/subtitleocr](https://github.com/IDisposable/jellyfin-plugin-subtitleocr). Same plugin ID. Install only one edition. The package targets Jellyfin Server 12.4.0 and .NET 10.

Add this catalog under Plugins, install Subtitle OCR 12.4.0.4 and restart Jellyfin.

`https://raw.githubusercontent.com/jolissipo/jellyfin-plugin-subtitleocr/main/manifest.json`

## Test one file

1. Set **Exact media path** to the full movie or episode path as seen by Jellyfin. Verify the saved path before starting. A blank path includes the whole library.
2. Select **SubRip**. For a read-only mount choose **Jellyfin metadata only**. Automatic checks the media folder first and falls back to the item's internal metadata directory. Both locations are checked for write access before extraction. Include internal metadata in backups.
3. Save and run **OCR image-based subtitles** once in Scheduled Tasks. Check **Extracted Subtitles** and the server logs. The plugin queues a metadata refresh after writing a subtitle. Select the external OCR text track in the player.
4. Review the text and timings. OCR can make mistakes. **Reprocess** applies current preferences to previously logged items. A failed quality check leaves earlier outputs intact. Changed names or formats can leave old files in place. Use a unique tag and leave overwrite off for the first test.

## Language priorities

Use commas for independent requests and `>` for ordered alternatives. For example, `fr-CA > fra, es-ES > spa > es-419` selects up to two languages. Each chain selects all matching tracks at the first available level. When skipping text is enabled, text at that level satisfies the request. Fallback concerns availability before OCR. Recognition failure does not select another language.

- `pt-PT > por > pt-BR` prefers Portugal, then unspecified Portuguese, then Brazil. Older checkbox settings migrate on load.
- `pt-*` matches the entire Portuguese family. Use `und` for untagged tracks or `*` for everything.
- The plugin uses tags visible to ffprobe and explicit regional codes in titles. Common Portuguese title labels are supported. Generic codes do not prove a region. A generic Portuguese track keeps `por`. Some formats lose regional information. Language selection does not supply OCR training data for new scripts.

## Automatic jobs

Opt in to new items and/or replacements after testing. Clear the path restriction to cover the library. Events are scoped to movies and episodes on local filesystem paths. Enabling the options does not run OCR on the backlog. A replacement needs a Jellyfin update with changed path, size or modification time. Replacements can refresh matching tagged files from the extraction log.

The queue waits 60 seconds by default, checks stability twice, processes one file at a time by default (up to three), and retries selected IO or process failures twice by default. Pending jobs are in memory. Use the scheduled task to catch up after downtime. The run lock prevents overlap with manual scans and reprocessing.

FFmpeg copies only selected tracks and emits a framecrc timing index in the same pass. A legacy two-pass path handles missing framecrc support. Logs separate demux from OCR and correction times. Large MKVs still require a sequential read. Dictionary downloads are optional.

## Build

Run `dotnet build Jellyfin.Plugin.SubtitleOcr -c Release` and `dotnet test SubtitleOcr.Core.Tests`. Package the three DLLs listed in build.yaml with LICENSE and NOTICE.md. See [Portuguese test instructions](TESTE-PT.txt).
