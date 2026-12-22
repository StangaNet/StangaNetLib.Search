using System.IO.Compression;
using System.Text;
using System.Xml;
using Microsoft.Extensions.Options;
using StangaNetLib.Core.Common;
using StangaNetLib.Core.Guards;
using StangaNetLib.Search.Abstractions;
using StangaNetLib.Search.Settings;
using UglyToad.PdfPig;

namespace StangaNetLib.Search.Implementations;

internal sealed class TextExtractor(IOptions<TextExtractionSettings>? options = null) : ITextExtractor
{
    private const string PdfType = "application/pdf";
    private const string DocxType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    private static readonly HashSet<string> TextTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "text/plain", "text/markdown", "text/x-markdown", "text/csv",
    };

    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".markdown", ".csv",
    };

    private readonly long _maxInputBytes = (options?.Value ?? new TextExtractionSettings()).MaxInputBytes;

    private enum Kind
    {
        Text,
        Pdf,
        Docx,
    }

    public bool IsSupported(string? contentType, string? fileName) => KindOf(contentType, fileName) is not null;

    public async Task<Result<string>> ExtractAsync(
        Stream content,
        string? contentType,
        string? fileName,
        int maxChars,
        CancellationToken cancellationToken = default)
    {
        Guard.Against.Null(content, nameof(content));
        Guard.Against.NegativeOrZero(maxChars, nameof(maxChars));

        if (KindOf(contentType, fileName) is not { } kind)
            return Result<string>.Failure(new Error(
                "Search.TextExtraction.UnsupportedFormat",
                "Text can be extracted only from plain text, Markdown, CSV, PDF, and .docx files.",
                ErrorType.Validation));

        if (content.CanSeek && content.Length - content.Position > _maxInputBytes)
            return TooLarge();

        // PdfPig and ZipArchive need a seekable stream.
        var seekable = content;
        if (!content.CanSeek)
        {
            var buffered = await BufferAsync(content, cancellationToken).ConfigureAwait(false);
            if (buffered is null)
                return TooLarge();
            seekable = buffered;
        }

        try
        {
            var text = kind switch
            {
                Kind.Text => await ReadTextAsync(seekable, maxChars, cancellationToken).ConfigureAwait(false),
                Kind.Pdf => ReadPdf(seekable, maxChars, cancellationToken),
                _ => ReadDocx(seekable, maxChars, cancellationToken),
            };
            return Result<string>.Success(Normalize(text, maxChars));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Result<string>.Failure(new Error(
                "Search.TextExtraction.Failed",
                $"The file could not be read: {ex.Message}",
                ErrorType.Internal));
        }
        finally
        {
            if (!ReferenceEquals(seekable, content))
                await seekable.DisposeAsync().ConfigureAwait(false);
        }
    }

    private Result<string> TooLarge() => Result<string>.Failure(new Error(
        "Search.TextExtraction.TooLarge",
        $"The file exceeds the {_maxInputBytes}-byte limit for text extraction.",
        ErrorType.Validation));

    private async Task<MemoryStream?> BufferAsync(Stream content, CancellationToken cancellationToken)
    {
        var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > _maxInputBytes)
            {
                await buffer.DisposeAsync().ConfigureAwait(false);
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        buffer.Position = 0;
        return buffer;
    }

    private static Kind? KindOf(string? contentType, string? fileName)
    {
        var type = contentType?.Split(';')[0].Trim();
        if (type is not null && TextTypes.Contains(type))
            return Kind.Text;
        if (string.Equals(type, PdfType, StringComparison.OrdinalIgnoreCase))
            return Kind.Pdf;
        if (string.Equals(type, DocxType, StringComparison.OrdinalIgnoreCase))
            return Kind.Docx;

        var extension = Path.GetExtension(fileName ?? string.Empty);
        if (TextExtensions.Contains(extension))
            return Kind.Text;
        if (string.Equals(extension, ".pdf", StringComparison.OrdinalIgnoreCase))
            return Kind.Pdf;
        if (string.Equals(extension, ".docx", StringComparison.OrdinalIgnoreCase))
            return Kind.Docx;
        return null;
    }

    private static async Task<string> ReadTextAsync(Stream stream, int maxChars, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var buffer = new char[Math.Min(maxChars, 64 * 1024)];
        var text = new StringBuilder();
        int read;
        while (text.Length < maxChars
               && (read = await reader.ReadAsync(
                   buffer.AsMemory(0, Math.Min(buffer.Length, maxChars - text.Length)), cancellationToken)
                   .ConfigureAwait(false)) > 0)
        {
            text.Append(buffer, 0, read);
        }

        return text.ToString();
    }

    private static string ReadPdf(Stream stream, int maxChars, CancellationToken cancellationToken)
    {
        using var pdf = PdfDocument.Open(stream);
        var text = new StringBuilder();
        foreach (var page in pdf.GetPages())
        {
            cancellationToken.ThrowIfCancellationRequested();
            text.AppendJoin(' ', page.GetWords().Select(w => w.Text)).Append('\n');
            if (text.Length >= maxChars)
                break;
        }

        return text.ToString();
    }

    private static string ReadDocx(Stream stream, int maxChars, CancellationToken cancellationToken)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        var entry = zip.GetEntry("word/document.xml");
        if (entry is null)
            return string.Empty;

        using var entryStream = entry.Open();
        // DTDs and external entities are disabled: document.xml comes from untrusted uploads.
        using var xml = XmlReader.Create(
            entryStream,
            new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        var text = new StringBuilder();
        while (text.Length < maxChars && xml.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (xml.NodeType != XmlNodeType.Element)
                continue;

            switch (xml.LocalName)
            {
                case "t":
                    text.Append(xml.ReadElementContentAsString());
                    break;
                case "p":
                case "br":
                case "tab":
                    text.Append(' ');
                    break;
            }
        }

        return text.ToString();
    }

    private static string Normalize(string text, int maxChars)
    {
        // NUL is rejected by PostgreSQL text columns; collapsing whitespace keeps the index small.
        var normalized = new StringBuilder(Math.Min(text.Length, maxChars));
        var pendingSpace = false;
        foreach (var c in text)
        {
            if (normalized.Length >= maxChars)
                break;

            if (char.IsWhiteSpace(c) || char.IsControl(c))
            {
                pendingSpace = normalized.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                if (normalized.Length + 1 >= maxChars)
                    break;
                normalized.Append(' ');
                pendingSpace = false;
            }

            normalized.Append(c);
        }

        return normalized.ToString();
    }
}
