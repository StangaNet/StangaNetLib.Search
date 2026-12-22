using System.ComponentModel.DataAnnotations;

namespace StangaNetLib.Search.Settings;

/// <summary>Options for <see cref="Abstractions.ITextExtractor"/>.</summary>
public sealed class TextExtractionSettings
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "SearchTextExtraction";

    /// <summary>
    /// Largest input accepted, in bytes (default 50 MiB). Larger files fail with
    /// <c>Search.TextExtraction.TooLarge</c> instead of being buffered into memory.
    /// </summary>
    [Range(1, long.MaxValue)]
    public long MaxInputBytes { get; set; } = 50L * 1024 * 1024;
}
