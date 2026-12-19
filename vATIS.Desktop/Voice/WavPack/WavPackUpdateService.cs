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

            try
            {
                var remote = await FetchManifest(updateUrl);
                if (remote == null)
                {
                    results.Add($"{pack.DisplayName}: the update URL did not return a manifest.");
                    continue;
                }

                if (remote.UpdateSerial == null)
                {
                    results.Add($"{pack.DisplayName}: the remote manifest has no updateSerial, skipping.");
                    continue;
                }

                if (local.UpdateSerial != null && remote.UpdateSerial <= local.UpdateSerial)
                {
                    continue;
                }

                // A separate archive URL keeps the serial check cheap: the manifest is small, the archive is not.
                if (!string.IsNullOrWhiteSpace(local.UpdateZipUrl) &&
                    Uri.TryCreate(local.UpdateZipUrl, UriKind.Absolute, out var zipUrl))
                {
                    await ApplyArchive(pack, zipUrl);
                }
                else
                {
                    await Update(pack, updateUrl, remote);
                }

                results.Add($"{pack.DisplayName}: updated to serial {remote.UpdateSerial}.");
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
