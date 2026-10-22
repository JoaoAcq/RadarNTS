using System.Globalization;
using System.Text;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace NtRadar.Infrastructure.Tests.Pdf;

// Gera PDFs pequenos em memória para os testes (nenhum PDF real no repositório, nenhum acesso à rede)
internal static class TestPdfFactory
{
    // PDF gerado pelo PdfDocumentBuilder do próprio PdfPig. A fonte Standard 14 do builder só escreve caracteres
    // da StandardEncoding (sem "ç", "ã" etc.), por isso aqui só entra texto ASCII
    public static byte[] BuildWithPdfPig(params string[][] pages)
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);

        foreach (var lines in pages)
        {
            var page = builder.AddPage(PageSize.A4);
            var y = 780d;

            foreach (var line in lines)
            {
                page.AddText(line, 12, new PdfPoint(40, y), font);
                y -= 20;
            }
        }

        return builder.Build();
    }

    // PDF escrito à mão com Helvetica em /WinAnsiEncoding (a codificação usual dos PDFs das NTs), o que permite
    // acentos do português. Cada página é uma lista de linhas; lista vazia gera uma página em branco
    public static byte[] Build(params string[][] pages)
    {
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            string.Empty, // /Pages, preenchido depois que os ids das páginas forem conhecidos
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>",
        };

        var pageIds = new List<int>();
        foreach (var lines in pages)
        {
            var content = BuildContentStream(lines);
            objects.Add($"<< /Length {content.Length} >>\nstream\n{content}\nendstream");
            var contentId = objects.Count;

            objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 3 0 R >> >> /Contents {contentId} 0 R >>");
            pageIds.Add(objects.Count);
        }

        objects[1] = $"<< /Type /Pages /Kids [{string.Join(' ', pageIds.Select(id => $"{id} 0 R"))}] /Count {pageIds.Count} >>";

        return Write(objects, string.Empty);
    }

    // PDF mínimo cifrado com o Standard Security Handler (R2) cujo /U não confere com a senha vazia:
    // simula um documento que exige senha de usuário para abrir
    public static byte[] BuildEncryptedRequiringPassword()
    {
        var hex32 = new string('A', 64);
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] >>",
            $"<< /Filter /Standard /V 1 /R 2 /O <{hex32}> /U <{hex32}> /P -4 >>",
        };

        var id = new string('0', 32);
        return Write(objects, $" /Encrypt 4 0 R /ID [<{id}> <{id}>]");
    }

    // Uma linha por bloco de texto, de cima para baixo
    private static string BuildContentStream(string[] lines)
    {
        var builder = new StringBuilder();
        var y = 780;

        foreach (var line in lines)
        {
            builder.Append(CultureInfo.InvariantCulture, $"BT /F1 12 Tf 40 {y} Td ({EscapeWinAnsi(line)}) Tj ET\n");
            y -= 20;
        }

        return builder.ToString();
    }

    // String literal do PDF: escapa ( ) \ e escreve os bytes acima de 0x7F em octal (Latin-1 = WinAnsi para os acentos)
    private static string EscapeWinAnsi(string text)
    {
        var builder = new StringBuilder();
        foreach (var value in Encoding.Latin1.GetBytes(text))
        {
            if (value is (byte)'(' or (byte)')' or (byte)'\\')
            {
                builder.Append('\\').Append((char)value);
            }
            else if (value > 0x7E)
            {
                builder.Append('\\').Append(Convert.ToString(value, 8).PadLeft(3, '0'));
            }
            else
            {
                builder.Append((char)value);
            }
        }

        return builder.ToString();
    }

    // Serializa os objetos (ids a partir de 1) com tabela xref e trailer; todo o conteúdo é ASCII
    private static byte[] Write(IReadOnlyList<string> objects, string trailerExtras)
    {
        var builder = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Count; i++)
        {
            offsets.Add(builder.Length);
            builder.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xrefOffset = builder.Length;
        builder.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            builder.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        builder.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R{trailerExtras} >>\n");
        builder.Append(CultureInfo.InvariantCulture, $"startxref\n{xrefOffset}\n%%EOF\n");

        return Encoding.ASCII.GetBytes(builder.ToString());
    }
}
