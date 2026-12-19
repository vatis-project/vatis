// <copyright file="WavPackUpdateService.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using Serilog;
using Vatsim.Vatis.Io;

namespace Vatsim.Vatis.Voice.WavPack;

/// <inheritdoc />
public class WavPackUpdateService : IWavPackUpdateService
{
    private const long MaxExtractedBytes = 500L * 1024 * 1024;
    private const int MaxEntries = 5000;

    private readonly IDownloader _downloader;

    /// <summary>
    /// Initializes a new instance of the <see cref="WavPackUpdateService"/> class.
    /// </summary>
    /// <param name="downloader">The downloader used to fetch manifests, archives and clips.</param>
    public WavPackUpdateService(IDownloader downloader)
    {
        _downloader = downloader;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> CheckForUpdates()
    {
        var results = new List<string>();
        foreach (var pack in WavPackLibrary.List())
        {
            WavPackManifest local;
            try
            {
                local = WavPackManifestStore.Load(pack.Folder);
            }
            catch (WavPackException)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(local.UpdateUrl) ||
                !Uri.TryCreate(local.UpdateUrl, UriKind.Absolute, out var updateUrl))
            {
                continue;
            }

            // The serial lives in the document, so an archive here would mean downloading the whole pack to check.
            if (updateUrl.AbsolutePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                results.Add($"{pack.DisplayName}: updateUrl must point at a manifest.json or an update document, not an archive.");
                continue;
            }

            try
            {
                var document = await _downloader.DownloadStringAsync(BustCache(updateUrl));

                // A document carrying clips is the pack's full manifest; anything else is a small update document.
                var isManifest = document.Contains("\"clips\"", StringComparison.Ordinal);
                var remote = isManifest
                    ? System.Text.Json.JsonSerializer.Deserialize(document, WavPackJsonContext.Default.WavPackManifest)
                    : null;
                var info = isManifest
                    ? null
                    : System.Text.Json.JsonSerializer.Deserialize(document, WavPackJsonContext.Default.WavPackUpdateInfo);

                int? serial;
                if (isManifest)
                {
                    serial = remote?.UpdateSerial;
                    if (serial == null)
                    {
                        results.Add($"{pack.DisplayName}: the remote manifest has no updateSerial, skipping.");
                        continue;
                    }
                }
                else
                {
                    serial = info?.UpdateSerial;
                    if (serial == null)
                    {
                        results.Add($"{pack.DisplayName}: the update document has no updateSerial, skipping.");
                        continue;
                    }
                }

                if (local.UpdateSerial != null && serial <= local.UpdateSerial)
                {
                    continue;
                }

                await Apply(pack, local, remote, info, updateUrl, serial.Value);
                results.Add($"{pack.DisplayName}: updated to serial {serial}.");
            }
            catch (Exception ex)
            {
                Log.Error(ex, $"Failed to update voice pack {pack.DisplayName}");
                results.Add($"{pack.DisplayName}: {ex.Message}");
            }
        }

        return results;
    }

    /// <summary>
    /// Parses a URL, returning null when it is blank or not absolute.
    /// </summary>
    private static Uri? ParseAbsolute(string? url) =>
        !string.IsNullOrWhiteSpace(url) && Uri.TryCreate(url, UriKind.Absolute, out var parsed) ? parsed : null;

    /// <summary>
    /// Finds the folder inside an extracted archive that holds the pack's manifest, allowing the archive to wrap its
    /// contents in a single top-level folder.
    /// </summary>
    private static string FindPackRoot(string temp)
    {
        if (File.Exists(Path.Combine(temp, WavPackManifestStore.FileName)))
        {
            return temp;
        }

        var folders = Directory.EnumerateDirectories(temp).ToList();
        if (folders.Count == 1 && File.Exists(Path.Combine(folders[0], WavPackManifestStore.FileName)))
        {
            return folders[0];
        }

        throw new WavPackException("The archive does not contain a manifest.json.");
    }

    /// <summary>
    /// Extracts a pack archive, rejecting unsafe paths and oversized archives.
    /// </summary>
    private static void ExtractZip(byte[] zip, string dest)
    {
        using var archive = new ZipArchive(new MemoryStream(zip, writable: false), ZipArchiveMode.Read);
        if (archive.Entries.Count > MaxEntries || archive.Entries.Sum(e => e.Length) > MaxExtractedBytes)
        {
            throw new WavPackException("The voice pack archive is too large.");
        }

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dest)) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(dest);
        foreach (var entry in archive.Entries)
        {
            if (entry.Name.Length == 0)
            {
                continue; // directory entry
            }

            var target = Path.GetFullPath(Path.Combine(dest, entry.FullName));
            if (!target.StartsWith(root, StringComparison.Ordinal))
            {
                throw new WavPackException("The voice pack archive contains an unsafe file path.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, true);
        }
    }

    /// <summary>
    /// Appends a cache buster so a fresh archive or serial is always seen.
    /// </summary>
    private static string BustCache(Uri url)
    {
        var separator = url.Query.Length == 0 ? '?' : '&';
        return $"{url}{separator}vatisUpdate={DateTimeOffset.UtcNow.ToUnixTimeSeconds()}";
    }

    private static string NewTempFolder()
    {
        var temp = Path.Combine(Path.GetTempPath(), "vatis-voicepack-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        return temp;
    }

    private static void DeleteTemp(string temp)
    {
        try
        {
            Directory.Delete(temp, true);
        }
        catch (IOException)
        {
            // best effort
        }
    }

    /// <summary>
    /// Replaces the pack from the archive or the clip URLs the update document points at.
    /// </summary>
    private async Task Apply(WavPackInfo pack, WavPackManifest local, WavPackManifest? remote,
        WavPackUpdateInfo? info, Uri updateUrl, int serial)
    {
        var zipUrl = ParseAbsolute(info?.UpdateZipUrl) ?? ParseAbsolute(local.UpdateZipUrl);
        if (zipUrl != null)
        {
            await ApplyArchive(pack, zipUrl);
            return;
        }

        // A full manifest at updateUrl doubles as the clip base; otherwise the document must name one.
        var manifestUrl = ParseAbsolute(info?.ManifestUrl) ?? (remote != null ? updateUrl : null);
        if (manifestUrl != null)
        {
            var manifest = remote ?? await FetchManifest(manifestUrl);
            if (manifest == null)
            {
                throw new WavPackException("The update document's manifestUrl did not return a manifest.");
            }

            await Update(pack, manifestUrl, manifest);
            return;
        }

        throw new WavPackException(
            $"The update document for serial {serial} has no updateZipUrl or manifestUrl to download from.");
    }

    /// <summary>
    /// Downloads a zip archive and replaces the pack with the pack it contains, without checking the serial.
    /// </summary>
    private async Task ApplyArchive(WavPackInfo pack, Uri zipUrl)
    {
        var (temp, root) = await FetchArchive(zipUrl);
        try
        {
            WavPackLibrary.ApplyUpdate(pack.Folder, root, WavPackManifestStore.Load(root));
        }
        finally
        {
            DeleteTemp(temp);
        }
    }

    /// <summary>
    /// Downloads a zip archive and extracts it, returning the temporary folder and the pack root inside it.
    /// </summary>
    private async Task<(string Temp, string Root)> FetchArchive(Uri zipUrl)
    {
        var temp = NewTempFolder();
        var bytes = await _downloader.DownloadBytesAsync(BustCache(zipUrl), new Progress<int>());
        ExtractZip(bytes, temp);
        return (temp, FindPackRoot(temp));
    }

    /// <summary>
    /// Downloads the remote manifest, bypassing any cache so a fresh serial is always seen.
    /// </summary>
    private async Task<WavPackManifest?> FetchManifest(Uri manifestUrl)
    {
        var json = await _downloader.DownloadStringAsync(BustCache(manifestUrl));
        return System.Text.Json.JsonSerializer.Deserialize(json, WavPackJsonContext.Default.WavPackManifest);
    }

    /// <summary>
    /// Downloads the remote clips into a temporary folder and replaces the pack with them.
    /// </summary>
    private async Task Update(WavPackInfo pack, Uri manifestUrl, WavPackManifest remote)
    {
        var temp = NewTempFolder();
        try
        {
            var clips = remote.Clips.Values.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            await Task.WhenAll(clips.Select(async clip =>
            {
                var uri = new Uri(manifestUrl, clip);
                var bytes = await _downloader.DownloadBytesAsync(uri.ToString(), new Progress<int>());
                var destination = Path.Combine(temp, clip);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                await File.WriteAllBytesAsync(destination, bytes);
            }));

            WavPackLibrary.ApplyUpdate(pack.Folder, temp, remote);
        }
        finally
        {
            DeleteTemp(temp);
        }
    }
}
