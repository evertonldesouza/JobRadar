using System.IO.Compression;
using System.Text;
using JobRadar.Application.Abstractions;
using JobRadar.Infrastructure.Services;

namespace JobRadar.Tests.Infrastructure;

public sealed class ResumeTextExtractorTests
{
    private readonly ResumeTextExtractor _extractor = new();

    [Fact]
    public async Task ExtractTextAsync_ReadsUtf8TextFile()
    {
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes("Ana Silva\nBackend .NET developer"));
        var text = await _extractor.ExtractTextAsync(stream, "resume.txt");
        Assert.Contains("Ana Silva", text);
        Assert.Contains("Backend .NET developer", text);
    }

    [Fact]
    public async Task ExtractTextAsync_ReadsDocxParagraphs()
    {
        await using var stream = CreateDocx("Ana Silva", "C# e PostgreSQL");
        var text = await _extractor.ExtractTextAsync(stream, "resume.docx");
        Assert.Contains("Ana Silva", text);
        Assert.Contains("C# e PostgreSQL", text);
    }

    [Fact]
    public async Task ExtractTextAsync_ReadsTextLayerFromPdf()
    {
        await using var stream = CreatePdf("Alex Developer");
        var text = await _extractor.ExtractTextAsync(stream, "resume.pdf");
        Assert.Contains("Alex Developer", text);
    }

    [Theory]
    [InlineData("resume.doc", "not a supported file")]
    [InlineData("resume.pdf", "not a PDF")]
    [InlineData("resume.docx", "not a DOCX")]
    public async Task ExtractTextAsync_RejectsUnsupportedOrMismatchedContent(string fileName, string content)
    {
        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));
        await Assert.ThrowsAsync<ResumeExtractionException>(() => _extractor.ExtractTextAsync(stream, fileName));
    }

    [Fact]
    public async Task ExtractTextAsync_RejectsFilesAboveFiveMiB()
    {
        await using var stream = new MemoryStream(new byte[5 * 1024 * 1024 + 1]);
        await Assert.ThrowsAsync<ResumeExtractionException>(() => _extractor.ExtractTextAsync(stream, "resume.txt"));
    }

    private static MemoryStream CreateDocx(params string[] paragraphs)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("word/document.xml");
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            writer.Write("<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body>");
            foreach (var paragraph in paragraphs)
                writer.Write($"<w:p><w:r><w:t>{System.Security.SecurityElement.Escape(paragraph)}</w:t></w:r></w:p>");
            writer.Write("</w:body></w:document>");
        }
        stream.Position = 0;
        return stream;
    }

    private static MemoryStream CreatePdf(string text)
    {
        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            $"<< /Length {Encoding.ASCII.GetByteCount($"BT /F1 12 Tf 72 720 Td ({text}) Tj ET")} >>\nstream\nBT /F1 12 Tf 72 720 Td ({text}) Tj ET\nendstream"
        };
        var output = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int> { 0 };
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(output.ToString()));
            output.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var xrefOffset = Encoding.ASCII.GetByteCount(output.ToString());
        output.Append($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets.Skip(1)) output.Append($"{offset:D10} 00000 n \n");
        output.Append($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF");
        return new MemoryStream(Encoding.ASCII.GetBytes(output.ToString()));
    }
}
