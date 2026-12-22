using StangaNetLib.Core.Common;

namespace StangaNetLib.Search.Abstractions;

/// <summary>
/// Extracts plain text from stored files so it can be indexed for full-text search.
/// Supported formats: plain text, Markdown, CSV, PDF, and Word (<c>.docx</c>).
/// Register with <c>AddStangaNetLibSearchTextExtraction</c>.
/// </summary>
public interface ITextExtractor
{
    /// <summary>
    /// Returns <see langword="true"/> when the file kind can be extracted. The content type is checked first
    /// (parameters such as <c>; charset=utf-8</c> are ignored), then the file extension.
    /// </summary>
    /// <param name="contentType">MIME type of the file, if known.</param>
    /// <param name="fileName">File name, used for its extension when the content type is missing or generic.</param>
    bool IsSupported(string? contentType, string? fileName);

    /// <summary>
    /// Extracts at most <paramref name="maxChars"/> characters of text. Whitespace and control characters are
    /// collapsed to single spaces and NUL characters are removed, so the result can be stored in any text column.
    /// </summary>
    /// <param name="content">The file content. Non-seekable streams are buffered (up to <c>MaxInputBytes</c>).</param>
    /// <param name="contentType">MIME type of the file, if known.</param>
    /// <param name="fileName">File name, used for its extension when the content type is missing or generic.</param>
    /// <param name="maxChars">Maximum number of characters to return. Must be greater than zero.</param>
    /// <param name="cancellationToken">Cancels the extraction; checked between pages and XML nodes.</param>
    /// <returns>
    /// The extracted text (possibly empty); <c>Search.TextExtraction.UnsupportedFormat</c> when the file kind is not
    /// supported; <c>Search.TextExtraction.TooLarge</c> when the input exceeds <c>MaxInputBytes</c>; or
    /// <c>Search.TextExtraction.Failed</c> when the file is corrupt or cannot be parsed.
    /// </returns>
    Task<Result<string>> ExtractAsync(
        Stream content,
        string? contentType,
        string? fileName,
        int maxChars,
        CancellationToken cancellationToken = default);
}
