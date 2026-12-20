using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using JobRadar.Application.Abstractions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace JobRadar.Infrastructure.Services;

/// <summary>Extracts bounded text from local resume documents; the source document is never retained.</summary>
public sealed class ResumeTextExtractor : IResumeTextExtractor
{
    public const int MaxFileBytes = 5 * 1024 * 1024;
    public const int MaxTextCharacters = 100_000;
    private static readonly byte[] PdfSignature = "%PDF-"u8.ToArray();
    private static readonly byte[] ZipSignature = [0x50, 0x4B, 0x03, 0x04];

    public async Task<string> ExtractTextAsync(Stream document, string fileName, CancellationToken cancellationToken = default)
    {
        if (document is null || !document.CanRead)
            throw new ResumeExtractionException("Não foi possível ler o arquivo enviado.");

        var extension = Path.GetExtension(fileName ?? "").ToLowerInvariant();
        if (extension is not (".txt" or ".md" or ".pdf" or ".docx"))
            throw new ResumeExtractionException("Formato não suportado. Envie PDF, DOCX, TXT ou Markdown.");

        var bytes = await ReadBoundedAsync(document, cancellationToken);
        try
        {
            var text = extension switch
            {
                ".txt" or ".md" => ExtractPlainText(bytes),
                ".pdf" => ExtractPdf(bytes),
                ".docx" => ExtractDocx(bytes),
                _ => throw new ResumeExtractionException("Formato não suportado.")
            };
            text = NormalizeText(text);
            if (string.IsNullOrWhiteSpace(text))
                throw new ResumeExtractionException("Não encontramos texto legível. PDFs digitalizados precisam de OCR, que ainda não é suportado.");
            return text.Length <= MaxTextCharacters ? text : text[..MaxTextCharacters];
        }
        catch (ResumeExtractionException)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is InvalidDataException or XmlException or DecoderFallbackException or ArgumentException or IOException)
        {
            throw new ResumeExtractionException("O arquivo está corrompido, protegido ou não corresponde à extensão informada.");
        }
        catch (Exception)
        {
            // Parsers podem lançar erros próprios para arquivos inválidos/criptografados;
            // não expor conteúdo do currículo, parser interno ou stack trace ao cliente.
            throw new ResumeExtractionException("Não foi possível extrair texto deste arquivo. Verifique se ele está íntegro e não protegido por senha.");
        }
    }

    private static async Task<byte[]> ReadBoundedAsync(Stream input, CancellationToken cancellationToken)
    {
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (output.Length + read > MaxFileBytes)
                throw new ResumeExtractionException("O arquivo excede o limite de 5 MiB.");
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
        if (output.Length == 0)
            throw new ResumeExtractionException("O arquivo está vazio.");
        return output.ToArray();
    }

    private static string ExtractPlainText(byte[] bytes)
    {
        var text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
        return text.TrimStart('\uFEFF');
    }

    private static string ExtractPdf(byte[] bytes)
    {
        if (!bytes.AsSpan().StartsWith(PdfSignature))
            throw new ResumeExtractionException("O arquivo não parece ser um PDF válido.");
        using var stream = new MemoryStream(bytes, writable: false);
        using var pdf = PdfDocument.Open(stream);
        var output = new StringBuilder();
        foreach (var page in pdf.GetPages())
        {
            if (output.Length >= MaxTextCharacters) break;
            if (output.Length > 0) output.AppendLine();
            var orderedText = ContentOrderTextExtractor.GetText(page);
            var remaining = MaxTextCharacters - output.Length;
            output.Append(orderedText.AsSpan(0, Math.Min(orderedText.Length, remaining)));
        }
        return output.ToString();
    }

    private static string ExtractDocx(byte[] bytes)
    {
        if (!bytes.AsSpan().StartsWith(ZipSignature))
            throw new ResumeExtractionException("O arquivo não parece ser um DOCX válido.");

        using var stream = new MemoryStream(bytes, writable: false);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
        if (archive.Entries.Sum(entry => entry.Length) > MaxFileBytes)
            throw new ResumeExtractionException("O conteúdo descompactado do DOCX excede o limite permitido.");
        var documentEntry = archive.GetEntry("word/document.xml")
            ?? throw new ResumeExtractionException("O DOCX não contém um documento principal válido.");
        using var xmlStream = documentEntry.Open();
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxFileBytes,
            IgnoreComments = true
        };
        using var reader = XmlReader.Create(xmlStream, settings);
        var xml = XDocument.Load(reader);
        XNamespace word = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        var paragraphs = xml.Descendants(word + "p")
            .Select(p => string.Concat(p.Descendants(word + "t").Select(t => t.Value)));
        return string.Join(Environment.NewLine, paragraphs);
    }

    private static string NormalizeText(string text) =>
        string.Join('\n', text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n').Select(line => line.Trim()))
            .Trim();
}
