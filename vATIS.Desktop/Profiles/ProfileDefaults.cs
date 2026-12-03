// <copyright file="ProfileDefaults.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Serilog;
using Vatsim.Vatis.Profiles.Models;

namespace Vatsim.Vatis.Profiles;

/// <summary>
/// Leaves default station and preset settings out of profile JSON, unless the source JSON already listed them.
/// </summary>
/// <remarks>
/// Profile properties are always written, as leaving out the version would skip future migrations. Contractions and
/// patterns are user content and are left alone.
/// </remarks>
internal static class ProfileDefaults
{
    // Used to match list items to their source when the source has no id for them.
    private static readonly string[] s_itemKeys = ["id", "name", "text", "pattern"];

    /// <summary>
    /// Removes default settings from a serialized profile.
    /// </summary>
    /// <param name="profile">The serialized profile.</param>
    /// <param name="sourceJson">The JSON the profile came from. Settings listed there are kept.</param>
    /// <param name="removeListed">Whether to remove defaults even if the source JSON lists them.</param>
    /// <returns>The profile without the added defaults, or the unchanged profile if they could not be removed.</returns>
    public static JsonNode Strip(JsonNode profile, string? sourceJson, bool removeListed = false)
    {
        try
        {
            var source = Parse(sourceJson);
            var result = profile.DeepClone();

            var stationDefaults = Normalize(new JsonObject { ["identifier"] = string.Empty, ["name"] = string.Empty },
                SourceGenerationContext.NewDefault.AtisStation).AsObject();

            foreach (var station in Objects(Get(result, "stations")))
            {
                StripStation(station, removeListed ? null : FindStation(source, station), removeListed,
                    stationDefaults.DeepClone().AsObject());
            }

            return Reorder(result, profile, source)!;
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException)
        {
            Log.Warning(ex, "Unable to remove default settings from profile");
            return profile;
        }
    }

    private static void StripStation(JsonObject station, JsonObject? source, bool removeListed, JsonObject defaults)
    {
        var context = SourceGenerationContext.NewDefault;
        var defaultFormat = defaults["atisFormat"]!;

        StripItems(station, source, "presets", new AtisPreset(), context.AtisPreset);
        StripItems(station, source, "airportConditionDefinitions", new StaticDefinition(string.Empty, 0),
            context.StaticDefinition);
        StripItems(station, source, "notamDefinitions", new StaticDefinition(string.Empty, 0),
            context.StaticDefinition);
        StripItems(station, source, "datisTextReplacements", new DatisTextReplacement(),
            context.DatisTextReplacement);

        // The format is large, so it's checked on its own rather than with the rest of the station.
        var format = station["atisFormat"] as JsonObject;
        station.Remove("atisFormat");
        defaults.Remove("atisFormat");

        if (format != null)
        {
            if (removeListed)
            {
                MatchDefaultCapitalization(format, defaultFormat);
            }

            var sourceFormat = Get(source, "atisFormat", out var listed) as JsonObject;
            StripUnit(format, defaultFormat, sourceFormat, context.AtisFormat);
            if (listed || format.Count > 0)
            {
                StripUnit(station, defaults, source, context.AtisStation);
                station["atisFormat"] = format;
                return;
            }
        }

        StripUnit(station, defaults, source, context.AtisStation);
    }

    private static void StripItems<T>(JsonObject station, JsonObject? source, string key, T defaultItem,
        JsonTypeInfo<T> typeInfo)
    {
        if (station[key] is not JsonArray items)
        {
            return;
        }

        var defaults = JsonSerializer.SerializeToNode(defaultItem, typeInfo)!;
        var sourceItems = Get(source, key) as JsonArray;
        foreach (var (item, index) in items.Select((item, index) => (item, index)))
        {
            if (item is JsonObject obj)
            {
                StripUnit(obj, defaults, FindItem(sourceItems, obj, index), typeInfo);
            }
        }
    }

    // Strips an object that can be loaded on its own. Loading is slow, so all the defaults are removed at once, and
    // any that don't load the same without being listed are then put back.
    private static void StripUnit<T>(JsonObject node, JsonNode defaults, JsonObject? source, JsonTypeInfo<T> typeInfo)
    {
        var original = node.DeepClone().AsObject();
        StripObject(node, defaults, source);
        if (JsonNode.DeepEquals(node, original))
        {
            return;
        }

        var expected = Comparable(Normalize(original, typeInfo), defaults)!;

        // A second pass catches anything that only differs once other settings are back.
        for (var pass = 0; pass < 2; pass++)
        {
            var actual = Comparable(Normalize(node, typeInfo), defaults)!;
            if (JsonNode.DeepEquals(actual, expected))
            {
                return;
            }

            Restore(node, original, expected, actual);
        }

        if (!JsonNode.DeepEquals(Comparable(Normalize(node, typeInfo), defaults), expected))
        {
            Log.Warning("Keeping default settings that could not be removed from {Type}", typeof(T).Name);
            Replace(node, original);
        }
    }

    // Puts back the settings that loaded differently from what was expected.
    private static void Restore(JsonObject node, JsonObject original, JsonNode? expected, JsonNode? actual)
    {
        foreach (var (key, value) in original)
        {
            var expectedValue = Get(expected, key);
            var actualValue = Get(actual, key);
            if (JsonNode.DeepEquals(expectedValue, actualValue))
            {
                continue;
            }

            if (node[key] is JsonObject child && value is JsonObject originalChild)
            {
                Restore(child, originalChild, expectedValue, actualValue);
            }
            else
            {
                node[key] = value?.DeepClone();
            }
        }
    }

    private static void Replace(JsonObject node, JsonObject original)
    {
        node.Clear();
        foreach (var (key, value) in original)
        {
            node[key] = value?.DeepClone();
        }
    }

    // An empty string means the same as a setting that is unset by default.
    private static JsonNode? Comparable(JsonNode? node, JsonNode? defaults)
    {
        if (node is not JsonObject obj)
        {
            return node?.DeepClone();
        }

        return new JsonObject(obj
            .Where(x => !(IsEmptyString(x.Value) && Get(defaults, x.Key) == null))
            .Select(x => KeyValuePair.Create(x.Key, Comparable(x.Value, Get(defaults, x.Key)))));
    }

    private static bool IsEmptyString(JsonNode? node)
    {
        return node?.GetValueKind() == JsonValueKind.String && node.GetValue<string>().Length == 0;
    }

    private static bool IsDefault(JsonNode? value, JsonNode? defaultValue)
    {
        return defaultValue == null
            ? IsEmptyString(value)
            : JsonNode.DeepEquals(Comparable(value, defaultValue), defaultValue);
    }

    // Older profiles list the default weather types capitalized, which still counts as the default.
    private static void MatchDefaultCapitalization(JsonObject format, JsonNode defaults)
    {
        if (Get(Get(format, "presentWeather"), "presentWeatherTypes") is not JsonObject types)
        {
            return;
        }

        var defaultTypes = Get(Get(defaults, "presentWeather"), "presentWeatherTypes");
        foreach (var (key, value) in types.ToList())
        {
            var defaultValue = Get(defaultTypes, key);
            if (defaultValue != null && string.Equals(value?.ToJsonString(), defaultValue.ToJsonString(),
                    StringComparison.OrdinalIgnoreCase))
            {
                types[key] = defaultValue.DeepClone();
            }
        }
    }

    private static void StripObject(JsonObject node, JsonNode? defaults, JsonObject? source)
    {
        foreach (var (key, value) in node.ToList())
        {
            var defaultValue = Get(defaults, key);
            var sourceValue = Get(source, key, out var inSource);
            if (!inSource && IsDefault(value, defaultValue))
            {
                node.Remove(key);
            }
            else if (value is JsonObject child)
            {
                StripObject(child, defaultValue, sourceValue as JsonObject);
            }
        }
    }

    // Returns the object as it would be saved again after loading the given JSON.
    private static JsonNode Normalize<T>(JsonNode node, JsonTypeInfo<T> typeInfo)
    {
        var loaded = node.Deserialize(typeInfo) ?? throw new JsonException("Result is null");
        return JsonSerializer.SerializeToNode(loaded, typeInfo)!;
    }

    // Keeps the property order of the source JSON, with anything new in the order it was serialized.
    private static JsonNode? Reorder(JsonNode? node, JsonNode? serialized, JsonNode? source)
    {
        if (node is JsonArray array)
        {
            return new JsonArray(array
                .Select((item, i) => Reorder(item, At(serialized, i), At(source, i)))
                .ToArray());
        }

        if (node is not JsonObject obj)
        {
            return node?.DeepClone();
        }

        var sourceKeys = (source as JsonObject)?.Select(x => x.Key).ToList() ?? [];
        var serializedKeys = (serialized as JsonObject)?.Select(x => x.Key).ToList() ?? [];
        var ordered = obj
            .OrderBy(x => IndexOrLast(sourceKeys, x.Key))
            .ThenBy(x => IndexOrLast(serializedKeys, x.Key));

        return new JsonObject(ordered.Select(x =>
            KeyValuePair.Create(x.Key, Reorder(x.Value, Get(serialized, x.Key), Get(source, x.Key)))));
    }

    private static int IndexOrLast(List<string> keys, string key)
    {
        var index = keys.FindIndex(x => string.Equals(x, key, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? int.MaxValue : index;
    }

    private static JsonNode? At(JsonNode? node, int index)
    {
        return node is JsonArray array && index < array.Count ? array[index] : null;
    }

    private static JsonNode? Parse(string? json)
    {
        return string.IsNullOrWhiteSpace(json)
            ? null
            : JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true });
    }

    private static IEnumerable<JsonObject> Objects(JsonNode? array)
    {
        return (array as JsonArray)?.OfType<JsonObject>() ?? [];
    }

    private static JsonObject? FindStation(JsonNode? sourceProfile, JsonObject station)
    {
        var sources = Objects(Get(sourceProfile, "stations")).ToList();
        return sources.Find(x => Matches(x, station, "id")) ??
               sources.Find(x => Matches(x, station, "identifier") && Matches(x, station, "atisType", "Combined"));
    }

    private static JsonObject? FindItem(JsonArray? sourceItems, JsonObject item, int index)
    {
        var sources = Objects(sourceItems).ToList();
        foreach (var key in s_itemKeys)
        {
            var match = sources.Find(x => Matches(x, item, key));
            if (match != null)
            {
                return match;
            }
        }

        // Only fall back to the position for items with nothing else to identify them.
        return s_itemKeys.Any(item.ContainsKey) ? null : At(sourceItems, index) as JsonObject;
    }

    private static bool Matches(JsonObject source, JsonObject target, string key, string? missingValue = null)
    {
        var value = Get(source, key)?.ToString() ?? missingValue;
        return value != null && string.Equals(value, Get(target, key)?.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private static JsonNode? Get(JsonNode? node, string key) => Get(node, key, out _);

    // Profile property names are matched without regard to case, the same as when they are deserialized.
    private static JsonNode? Get(JsonNode? node, string key, out bool found)
    {
        found = false;
        if (node is not JsonObject obj)
        {
            return null;
        }

        if (obj.TryGetPropertyValue(key, out var value))
        {
            found = true;
            return value;
        }

        var match = obj.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));
        found = match.Key != null;
        return match.Value;
    }
}
