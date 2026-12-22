using System.IO.Compression;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using StangaNetLib.Search.Abstractions;
using StangaNetLib.Search.Extensions;
using StangaNetLib.Search.Implementations;
using StangaNetLib.Search.Settings;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace StangaNetLib.Search.Tests;

public sealed class TextExtractorTests
{
    private const string DocxType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    private readonly ITextExtractor _sut = new TextExtractor();

    [Theory]
    [InlineData("text/plain", null, true)]
    [InlineData("text/csv; charset=utf-8", null, true)]
    [InlineData("application/pdf", null, true)]
    [InlineData(DocxType, null, true)]
    [InlineData("application/octet-stream", "notes.MD", true)]
    [InlineData(null, "report.pdf", true)]
    [InlineData(null, "letter.docx", true)]
    [InlineData("image/png", "photo.png", false)]
    [InlineData(null, "legacy.doc", false)]
    [InlineData(null, null, false)]
    public void IsSupported_UsesContentTypeThenExtension(string? contentType, string? fileName, bool expected)
        => _sut.IsSupported(contentType, fileName).Should().Be(expected);

    [Fact]
    public async Task PlainText_WithBom_IsDecodedAndWhitespaceCollapsed()
    {
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("  Ciao\r\n\tmondo  àèì \0 fine ")).ToArray();

        var result = await _sut.ExtractAsync(new MemoryStream(bytes), "text/plain", null, 1000);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("Ciao mondo àèì fine");
    }

    [Fact]
    public async Task Csv_DetectedByExtension()
    {
        var result = await _sut.ExtractAsync(Utf8("a,b\n1,2"), null, "data.csv", 1000);

        result.Value.Should().Be("a,b 1,2");
    }

    [Fact]
    public async Task MaxChars_TruncatesWithoutTrailingSpace()
    {
        var result = await _sut.ExtractAsync(Utf8("alpha beta gamma"), "text/plain", null, 6);

        result.Value.Should().Be("alpha");
        result.Value!.Length.Should().BeLessThanOrEqualTo(6);
    }

    [Fact]
    public async Task Docx_ReadsParagraphTextInOrder()
    {
        var docx = BuildDocx("<w:p><w:r><w:t>Verbale</w:t></w:r></w:p><w:p><w:r><w:t>del collegio</w:t></w:r><w:r><w:tab/><w:t>docenti</w:t></w:r></w:p>");

        var result = await _sut.ExtractAsync(new MemoryStream(docx), DocxType, null, 1000);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("Verbale del collegio docenti");
    }

    [Fact]
    public async Task Docx_WithDtd_FailsInsteadOfResolvingEntities()
    {
        var docx = BuildDocx(
            "<w:p><w:r><w:t>&xxe;</w:t></w:r></w:p>",
            prolog: "<!DOCTYPE w:document [<!ENTITY xxe SYSTEM \"file:///c:/windows/win.ini\">]>");

        var result = await _sut.ExtractAsync(new MemoryStream(docx), null, "evil.docx", 1000);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Search.TextExtraction.Failed");
    }

    [Fact]
    public async Task Docx_WithoutDocumentPart_ReturnsEmptyText()
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
            zip.CreateEntry("other.xml");

        var result = await _sut.ExtractAsync(new MemoryStream(buffer.ToArray()), DocxType, null, 1000);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task Pdf_ReadsWordsFromEveryPage()
    {
        var pdf = BuildPdf("Circolare numero 12", "Seconda pagina");

        var result = await _sut.ExtractAsync(new MemoryStream(pdf), "application/pdf", null, 1000);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be("Circolare numero 12 Seconda pagina");
    }

    [Fact]
    public async Task CorruptPdf_Fails()
    {
        var result = await _sut.ExtractAsync(Utf8("%PDF-1.7 not really a pdf"), "application/pdf", null, 1000);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Search.TextExtraction.Failed");
    }

    [Fact]
    public async Task UnsupportedFormat_FailsWithValidationError()
    {
        var result = await _sut.ExtractAsync(new MemoryStream([1, 2, 3]), "image/png", "photo.png", 1000);

        result.IsFailure.Should().BeTrue();
        result.Error.Code.Should().Be("Search.TextExtraction.UnsupportedFormat");
    }

    [Fact]
    public async Task NonSeekableStream_IsBuffered()
    {
        var pdf = BuildPdf("Da uno stream non ricercabile");

        var result = await _sut.ExtractAsync(new NonSeekableStream(pdf), null, "file.pdf", 1000);

        result.Value.Should().Be("Da uno stream non ricercabile");
    }

    [Fact]
    public async Task InputOverLimit_FailsAsTooLarge_ForSeekableAndNonSeekableStreams()
    {
        var sut = new TextExtractor(Options.Create(new TextExtractionSettings { MaxInputBytes = 10 }));
        var bytes = Encoding.UTF8.GetBytes(new string('x', 11));

        var seekable = await sut.ExtractAsync(new MemoryStream(bytes), "text/plain", null, 100);
        var nonSeekable = await sut.ExtractAsync(new NonSeekableStream(bytes), "text/plain", null, 100);

        seekable.Error.Code.Should().Be("Search.TextExtraction.TooLarge");
        nonSeekable.Error.Code.Should().Be("Search.TextExtraction.TooLarge");
    }

    [Fact]
    public async Task Cancellation_IsPropagated()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var act = () => _sut.ExtractAsync(new MemoryStream(BuildPdf("x")), "application/pdf", null, 100, cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task MaxChars_MustBePositive()
    {
        var act = () => _sut.ExtractAsync(Utf8("x"), "text/plain", null, 0);

        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public void AddStangaNetLibSearchTextExtraction_RegistersSingletonWithSettings()
    {
        var services = new ServiceCollection();
        services.AddStangaNetLibSearchTextExtraction(o => o.MaxInputBytes = 1234);
        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<ITextExtractor>().Should().BeSameAs(provider.GetRequiredService<ITextExtractor>());
        provider.GetRequiredService<IOptions<TextExtractionSettings>>().Value.MaxInputBytes.Should().Be(1234);
    }

    private static MemoryStream Utf8(string text) => new(Encoding.UTF8.GetBytes(text));

    private static byte[] BuildDocx(string bodyXml, string prolog = "")
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var writer = new StreamWriter(zip.CreateEntry("word/document.xml").Open(), Encoding.UTF8);
            writer.Write(
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" + prolog
                + "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>"
                + bodyXml + "</w:body></w:document>");
        }

        return buffer.ToArray();
    }

    private static byte[] BuildPdf(params string[] pages)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        foreach (var text in pages)
            builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4).AddText(text, 12, new UglyToad.PdfPig.Core.PdfPoint(50, 700), font);
        return builder.Build();
    }

    private sealed class NonSeekableStream(byte[] data) : MemoryStream(data)
    {
        public override bool CanSeek => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }
    }
}
