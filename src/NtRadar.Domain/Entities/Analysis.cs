using NtRadar.Domain.Common;
using NtRadar.Domain.Enums;

namespace NtRadar.Domain.Entities;

// Análise por IA de uma versão; Content é o objeto JSON do conteúdo já validado pela Application (T-303: só com os
// marcos cujo trecho foi achado no PDF), não a resposta bruta do provedor; mapeado como JSONB na T-103.
// Uma versão pode ter várias análises (reanálises); a mais recente (GeneratedAt) é a vigente
public sealed class Analysis : Entity
{
    // Construtor para o EF Core (T-103)
    private Analysis()
    {
        AiModel = string.Empty;
        Content = string.Empty;
    }

    private Analysis(Guid noteVersionId, string aiModel, string content, ImpactLevel impact, DateTimeOffset generatedAt)
    {
        NoteVersionId = noteVersionId;
        AiModel = aiModel;
        Content = content;
        Impact = impact;
        GeneratedAt = generatedAt;
    }

    public Guid NoteVersionId { get; private set; }

    public string AiModel { get; private set; }

    public string Content { get; private set; }

    public ImpactLevel Impact { get; private set; }

    public DateTimeOffset GeneratedAt { get; private set; }

    // generatedAt vem de quem chama (sem relógio no domínio, para ser testável)
    // Gravado em UTC (offset zero): o timestamptz do PostgreSQL/Npgsql exige isso, sem converter no EF
    public static Analysis Create(Guid noteVersionId, string aiModel, string content, ImpactLevel impact, DateTimeOffset generatedAt)
    {
        return new Analysis(
            Guard.NotEmpty(noteVersionId, "Versão da análise"),
            Guard.NotBlank(aiModel, "Modelo de IA"),
            Guard.JsonObject(content, "Conteúdo da análise"),
            Guard.Defined(impact, "Impacto"),
            Guard.NotDefault(generatedAt, "Data de geração").ToUniversalTime());
    }
}
