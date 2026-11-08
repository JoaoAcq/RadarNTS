using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using NtRadar.Application.Common;
using NtRadar.Application.Features.Analysis;
using NtRadar.Application.Features.Collection;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;
using NtRadar.Infrastructure.Persistence.Entities;

namespace NtRadar.Infrastructure.Persistence.Seed;

// Seed de desenvolvimento (T-407, F-04): NTs fictícias e genéricas para as telas do front sem depender da coleta e da IA.
// - Números com prefixo "EX " (formato realista, mas impossível de colidir com o número de uma NT coletada dos portais)
//   e títulos terminados em "(exemplo)"; PDFs em example.com (domínio reservado); nenhum nome de empresa.
// - Cobre as 4 categorias da D-09 e os estados que as telas mostram: várias versões (a nova substitui os marcos da
//   anterior), marcos passados/próximos/distantes, corrigido à mão, com e sem página de origem, marco não verificado
//   (um promovido, T-304), versão com RequiresMilestoneReview, análise Failed (3 tentativas), versão nova Pending e NT
//   concluída sem datas. Não cria usuários (sem senhas no seed).
// - Datas relativas ao "hoje" de Brasília da primeira execução (com o tempo os marcos próximos viram passados).
// - Idempotente: cada NT é pulada se o número já existe na categoria; a execução da coleta de exemplo só entra com a
//   tabela vazia. Rodar duas vezes não duplica nada.
// - Atenção: com a análise por IA ligada, o Worker tenta analisar a versão Pending (o PDF de example.com não é um PDF
//   válido e a análise acaba Failed); não há versão InProgress no seed.
internal sealed class DevelopmentDataSeeder(NtRadarDbContext context, TimeProvider timeProvider)
{
    public const string NumberPrefix = "EX ";

    private const string AiModel = "gemini-2.5-flash";

    private DateOnly _today;
    private DateTimeOffset _now;

    // Devolve quantas NTs foram inseridas (0 quando todas já existiam)
    public async Task<int> SeedAsync(CancellationToken cancellationToken = default)
    {
        _now = timeProvider.GetUtcNow();
        _today = BrazilCalendar.Today(timeProvider);

        Dictionary<string, Guid> categories = await EnsureCategoriesAsync(cancellationToken);

        int inserted = 0;
        int insertedVersions = 0;
        foreach (NoteSpec spec in BuildCatalog())
        {
            Guid categoryId = categories[spec.CategoryCode];
            bool exists = await context.TechnicalNotes.AnyAsync(note => note.CategoryId == categoryId && note.Number == spec.Number, cancellationToken);
            if (exists)
            {
                continue;
            }

            AddNote(spec, categoryId);
            inserted++;
            insertedVersions += spec.Versions.Count;
        }

        if (!await context.CollectionRuns.AnyAsync(cancellationToken))
        {
            SourceCollectionResult source = new("nfe", insertedVersions, inserted, insertedVersions, 0, 0, 0, 0, 0, 0, null);
            context.CollectionRuns.Add(CollectionRunEntity.From(
                CollectionRunRecord.FromSummary(_now.AddMinutes(-32), _now.AddMinutes(-30), fullSweep: true, new CollectionSummary([source]))));
        }

        await context.SaveChangesAsync(cancellationToken);
        return inserted;
    }

    // As 4 categorias vêm da migration SeedCategories; se faltar alguma (banco montado à mão), cria
    private async Task<Dictionary<string, Guid>> EnsureCategoriesAsync(CancellationToken cancellationToken)
    {
        (string Code, string Name)[] expected = [("NFE", "NF-e/NFC-e"), ("CTE", "CT-e"), ("MDFE", "MDF-e"), ("NFSE", "NFS-e Nacional")];
        Dictionary<string, Guid> categories = await context.Categories.ToDictionaryAsync(category => category.Code, category => category.Id, cancellationToken);

        foreach ((string code, string name) in expected.Where(category => !categories.ContainsKey(category.Code)))
        {
            Category category = Category.Create(code, name);
            context.Categories.Add(category);
            categories[code] = category.Id;
        }

        return categories;
    }

    private void AddNote(NoteSpec spec, Guid categoryId)
    {
        TechnicalNote note = TechnicalNote.Create(spec.Number, spec.Title, categoryId);
        context.TechnicalNotes.Add(note);

        foreach (VersionSpec versionSpec in spec.Versions)
        {
            NoteVersion version = NoteVersion.Create(
                note.Id,
                versionSpec.Version,
                Day(versionSpec.PublishedDays),
                new Uri($"https://example.com/notas-tecnicas/{Slug(spec.Number)}-v{Slug(versionSpec.Version)}.pdf"),
                FakeHash($"{spec.Number}|{versionSpec.Version}"));
            context.NoteVersions.Add(version);

            ApplyAnalysisState(version, versionSpec);

            List<AnalyzedMilestone> verified = [];
            foreach (MilestoneSpec milestoneSpec in versionSpec.Milestones)
            {
                Milestone milestone = Milestone.Create(
                    version.Id,
                    Day(milestoneSpec.Days),
                    milestoneSpec.Type,
                    milestoneSpec.Description,
                    milestoneSpec.Excerpt,
                    milestoneSpec.Page);

                if (milestoneSpec.Corrected)
                {
                    milestone.Correct(milestone.Date, milestone.Type, milestone.Description);
                }

                context.Milestones.Add(milestone);
                verified.Add(new AnalyzedMilestone(milestone.Date, milestone.Type, milestone.Description, milestoneSpec.Excerpt));
            }

            List<UnverifiedMilestone> unverified = [];
            foreach (UnverifiedSpec unverifiedSpec in versionSpec.Unverified ?? [])
            {
                UnverifiedMilestone item = new(
                    Day(unverifiedSpec.Days),
                    unverifiedSpec.Type,
                    unverifiedSpec.Description,
                    unverifiedSpec.Excerpt,
                    "O trecho citado não foi encontrado no texto do PDF.");

                // Promovido (T-304): vira marco corrigido à mão, com o trecho citado pela IA e sem página
                if (unverifiedSpec.Promoted)
                {
                    Milestone promoted = Milestone.Create(version.Id, item.Date, item.Type, item.Description, item.SourceExcerpt);
                    promoted.Correct(item.Date, item.Type, item.Description);
                    context.Milestones.Add(promoted);
                    item = item with { PromotedMilestoneId = promoted.Id };
                }

                unverified.Add(item);
            }

            if (versionSpec.Content is { } content)
            {
                NoteAnalysisContent analysisContent = content.Build(spec, verified) with { UnverifiedMilestones = unverified };
                context.Analyses.Add(Analysis.Create(
                    version.Id,
                    AiModel,
                    NoteAnalysisContentJson.Serialize(analysisContent),
                    content.Impact,
                    _now.AddDays(Math.Min(versionSpec.PublishedDays + 1, 0)).AddHours(-1)));
            }
        }
    }

    // Leva a versão ao estado de análise do seed pelos métodos do domínio (as tentativas contam em StartAnalysis)
    private void ApplyAnalysisState(NoteVersion version, VersionSpec spec)
    {
        switch (spec.Status)
        {
            case AnalysisStatus.Completed:
                version.StartAnalysis(_now);
                version.CompleteAnalysis(spec.RequiresMilestoneReview);
                break;
            case AnalysisStatus.Failed:
                version.StartAnalysis(_now);
                version.ResetAnalysis();
                version.StartAnalysis(_now);
                version.ResetAnalysis();
                version.StartAnalysis(_now);
                version.FailAnalysis();
                break;
        }
    }

    private DateOnly Day(int offset) => _today.AddDays(offset);

    private static string Slug(string? text) => (text ?? "sem-versao").Replace(NumberPrefix, "ex-", StringComparison.Ordinal).Replace('.', '-').Replace(' ', '-').ToLowerInvariant();

    // Hash fictício, mas no formato válido (SHA-256 em hexadecimal minúsculo), para a aba Documentação
    private static string FakeHash(string seed) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(seed)));

    private static IEnumerable<NoteSpec> BuildCatalog()
    {
        yield return new NoteSpec(
            "NFE",
            NumberPrefix + "2026.001",
            "Ajustes no leiaute da NF-e e novos campos de totais (exemplo)",
            [
                new VersionSpec("1.00", -60, AnalysisStatus.Completed,
                    [
                        new MilestoneSpec(-20, MilestoneType.Homologation, "Início da homologação do novo leiaute", "Ambiente de homologação disponível a partir da data indicada.", 3),
                        new MilestoneSpec(10, MilestoneType.Production, "Implantação em produção (data substituída pela versão 1.10)", "Implantação em produção na data prevista.", 3),
                    ],
                    Content: new ContentSpec(ImpactLevel.High, "Novo grupo de totais no leiaute", "Primeira versão da nota com o novo grupo de totais.")),
                new VersionSpec("1.10", -15, AnalysisStatus.Completed,
                    [
                        new MilestoneSpec(-5, MilestoneType.Homologation, "Homologação do novo grupo de totais", "O ambiente de homologação estará disponível a partir desta data.", 2),
                        new MilestoneSpec(12, MilestoneType.Production, "Implantação em produção", "A implantação em produção ocorrerá nesta data.", 2, Corrected: true),
                        new MilestoneSpec(75, MilestoneType.Mandatory, "Obrigatoriedade do preenchimento dos novos campos", "O preenchimento passa a ser obrigatório a partir desta data.", 5),
                    ],
                    Content: new ContentSpec(ImpactLevel.High, "Leiaute ganha grupo de totais e novas validações", "Revisão do leiaute com novos campos de totais, ajustes de regras de validação e cronograma de implantação em etapas.")),
            ]);

        yield return new NoteSpec(
            "NFE",
            NumberPrefix + "2026.002",
            "Novas regras de validação para a NFC-e (exemplo)",
            [
                new VersionSpec("1.00", -40, AnalysisStatus.Completed,
                    [
                        new MilestoneSpec(5, MilestoneType.Homologation, "Homologação das novas regras", "As novas regras entram em homologação nesta data.", 1),
                        new MilestoneSpec(25, MilestoneType.Production, "Produção das novas regras", "As regras passam a valer em produção nesta data.", 1),
                    ],
                    Content: new ContentSpec(ImpactLevel.Medium, "NFC-e com novas regras de rejeição", "Criação de regras de validação para campos de pagamento e identificação do consumidor.")),

                // A IA devolveu marcos, mas nenhum trecho foi achado no PDF: datas a revisar (o Cronograma segue a 1.00)
                new VersionSpec("1.01", -3, AnalysisStatus.Completed, [],
                    RequiresMilestoneReview: true,
                    Unverified:
                    [
                        new UnverifiedSpec(9, MilestoneType.Homologation, "Homologação adiada", "homologação adiada para a nova data"),
                        new UnverifiedSpec(33, MilestoneType.Production, "Produção adiada", "produção prevista para a nova data"),
                    ],
                    Content: new ContentSpec(ImpactLevel.Medium, "Cronograma das regras da NFC-e foi alterado", "Errata que altera o cronograma de implantação das novas regras de validação.")),
            ]);

        yield return new NoteSpec(
            "NFE",
            NumberPrefix + "2025.010",
            "Grupo de informações do responsável técnico (exemplo)",
            [
                new VersionSpec("1.00", -200, AnalysisStatus.Completed,
                    [
                        new MilestoneSpec(-150, MilestoneType.Homologation, "Homologação do grupo do responsável técnico", "Disponível em homologação nesta data.", 2),
                        new MilestoneSpec(-120, MilestoneType.Production, "Produção do grupo do responsável técnico", "Disponível em produção nesta data.", 2),
                        new MilestoneSpec(-90, MilestoneType.Mandatory, "Obrigatoriedade do grupo do responsável técnico", "Preenchimento obrigatório a partir desta data.", 3),
                    ],
                    Content: new ContentSpec(ImpactLevel.Low, "Identificação do responsável técnico", "Grupo opcional que passou a ser obrigatório para identificar o responsável técnico pelo sistema emissor.")),
            ]);

        yield return new NoteSpec(
            "CTE",
            NumberPrefix + "2026.003",
            "Evento de insucesso na entrega do CT-e (exemplo)",
            [
                new VersionSpec("1.00", -10, AnalysisStatus.Completed,
                    [
                        new MilestoneSpec(3, MilestoneType.Homologation, "Homologação do evento de insucesso na entrega", "O evento estará disponível em homologação a partir desta data.", 4),
                    ],
                    Unverified:
                    [
                        new UnverifiedSpec(40, MilestoneType.Production, "Produção do evento de insucesso na entrega", "produção do evento na data informada", Promoted: true),
                    ],
                    Content: new ContentSpec(ImpactLevel.Medium, "Novo evento para registrar entregas não realizadas", "Criação de evento para informar o insucesso na entrega, com motivo e tentativas.")),
            ]);

        // Análise falhou três vezes: a tela mostra o aviso e o PDF
        yield return new NoteSpec(
            "CTE",
            NumberPrefix + "2026.004",
            "Atualização do pacote de schemas do CT-e (exemplo)",
            [new VersionSpec("1.00", -2, AnalysisStatus.Failed, [])]);

        // Versão nova ainda sem análise: os marcos da 1.00 continuam vigentes
        yield return new NoteSpec(
            "MDFE",
            NumberPrefix + "2026.005",
            "Encerramento do MDF-e por evento (exemplo)",
            [
                new VersionSpec("1.00", -30, AnalysisStatus.Completed,
                    [
                        new MilestoneSpec(20, MilestoneType.Production, "Produção do novo evento de encerramento", "O evento entra em produção nesta data.", 2),
                        new MilestoneSpec(120, MilestoneType.Mandatory, "Obrigatoriedade do encerramento por evento", "O encerramento por evento passa a ser obrigatório.", 3),
                    ],
                    Content: new ContentSpec(ImpactLevel.Medium, "Encerramento do manifesto passa a ser por evento", "Mudança na forma de encerrar o manifesto, com novo evento e regras de validação.")),
                new VersionSpec("1.10", -1, AnalysisStatus.Pending, []),
            ]);

        // Concluída sem datas: a NT não aparece no Cronograma
        yield return new NoteSpec(
            "MDFE",
            NumberPrefix + "2025.007",
            "Ajuste na descrição de campos do MDF-e (exemplo)",
            [
                new VersionSpec("1.00", -100, AnalysisStatus.Completed, [],
                    Content: new ContentSpec(ImpactLevel.Low, "Só ajustes de descrição", "Correções de texto na descrição de campos, sem mudança de leiaute nem cronograma.")),
            ]);

        yield return new NoteSpec(
            "NFSE",
            NumberPrefix + "2026.006",
            "Leiaute nacional da NFS-e: novos grupos de tributação (exemplo)",
            [
                new VersionSpec("1.00", -50, AnalysisStatus.Completed,
                    [new MilestoneSpec(-25, MilestoneType.Homologation, "Homologação dos novos grupos (substituída)", "Homologação prevista para esta data.", 1)],
                    Content: new ContentSpec(ImpactLevel.High, "Novos grupos de tributação", "Primeira versão dos novos grupos de tributação do leiaute nacional.")),
                new VersionSpec("1.01", -8, AnalysisStatus.Completed,
                    [
                        new MilestoneSpec(-1, MilestoneType.Homologation, "Homologação dos novos grupos de tributação", "A homologação começa nesta data.", 2),
                        new MilestoneSpec(28, MilestoneType.Production, "Produção dos novos grupos de tributação", "A produção começa nesta data.", 2),
                        new MilestoneSpec(90, MilestoneType.Mandatory, "Obrigatoriedade dos novos grupos de tributação", "O uso passa a ser obrigatório nesta data.", 6),
                    ],
                    Content: new ContentSpec(ImpactLevel.High, "Leiaute nacional com novos grupos de tributação", "Inclusão de grupos de tributação no leiaute nacional, com novas regras e cronograma em três etapas.")),
            ]);
    }

    private sealed record NoteSpec(string CategoryCode, string Number, string Title, IReadOnlyList<VersionSpec> Versions);

    // Unverified: marcos da IA cujo trecho não foi achado no PDF (vão para unverifiedMilestones da análise)
    private sealed record VersionSpec(
        string Version,
        int PublishedDays,
        AnalysisStatus Status,
        IReadOnlyList<MilestoneSpec> Milestones,
        bool RequiresMilestoneReview = false,
        IReadOnlyList<UnverifiedSpec>? Unverified = null,
        ContentSpec? Content = null);

    private sealed record MilestoneSpec(int Days, MilestoneType Type, string Description, string Excerpt, int? Page, bool Corrected = false);

    private sealed record UnverifiedSpec(int Days, MilestoneType Type, string Description, string Excerpt, bool Promoted = false);

    // Conteúdo genérico de análise: manchete e resumo próprios; o resto é padrão para todas as NTs de exemplo
    private sealed record ContentSpec(ImpactLevel Impact, string Headline, string Summary)
    {
        public NoteAnalysisContent Build(NoteSpec note, IReadOnlyList<AnalyzedMilestone> milestones)
        {
            return new NoteAnalysisContent(
                Headline,
                Summary + " Conteúdo fictício gerado para desenvolvimento.",
                $"Descrever as mudanças da nota {note.Number} para quem mantém software fiscal.",
                Impact,
                Impact == ImpactLevel.High ? "Exige mudança de leiaute e novas validações no emissor." : null,
                [
                    "Revisar os campos e grupos citados na nota.",
                    "Atualizar as validações do emissor antes da produção.",
                    "Acompanhar o cronograma de homologação e produção.",
                ],
                milestones,
                new DeveloperAnalysis(
                    "Mudanças fictícias de exemplo, agrupadas por tipo.",
                    [
                        new DeveloperChange(DeveloperChangeKind.Field, "vExemplo", "Novo campo numérico opcional no grupo de totais."),
                        new DeveloperChange(DeveloperChangeKind.ValidationRule, "Regra 999", "Rejeição quando o campo de exemplo não confere com a soma dos itens."),
                        new DeveloperChange(DeveloperChangeKind.Schema, null, "Novo pacote de schemas com as alterações da nota."),
                    ]),
                [
                    new DocumentationReference("Manual de orientação (exemplo)", "Documento de referência fictício.", new Uri("https://example.com/manual-exemplo.pdf")),
                    new DocumentationReference("Pacote de schemas (exemplo)", null, null),
                ]);
        }
    }
}
