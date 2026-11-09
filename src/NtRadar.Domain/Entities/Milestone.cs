using NtRadar.Domain.Common;
using NtRadar.Domain.Enums;

namespace NtRadar.Domain.Entities;

// Marco do cronograma (homologação, produção, obrigatoriedade) de uma versão
// SourceExcerpt é o trecho do PDF de onde a IA tirou a data; nulo no cadastro manual
// A substituição dos marcos por uma versão nova é regra da T-102 (Services/MilestoneTimeline)
public sealed class Milestone : Entity
{
    // Construtor para o EF Core (T-103)
    private Milestone()
    {
        Description = string.Empty;
    }

    private Milestone(Guid noteVersionId, DateOnly date, MilestoneType type, string description, string? sourceExcerpt)
    {
        NoteVersionId = noteVersionId;
        Date = date;
        Type = type;
        Description = description;
        SourceExcerpt = sourceExcerpt;
    }

    public Guid NoteVersionId { get; private set; }

    public DateOnly Date { get; private set; }

    public MilestoneType Type { get; private set; }

    public string Description { get; private set; }

    public string? SourceExcerpt { get; private set; }

    public bool IsManuallyCorrected { get; private set; }

    // Página do PDF (a partir de 1) onde o trecho de origem foi achado (T-303); nula sem trecho ou quando não informada
    public int? SourcePage { get; private set; }

    public static Milestone Create(
        Guid noteVersionId,
        DateOnly date,
        MilestoneType type,
        string description,
        string? sourceExcerpt,
        int? sourcePage = null)
    {
        string? excerpt = Guard.OptionalText(sourceExcerpt);
        if (sourcePage is not null && (sourcePage < 1 || excerpt is null))
        {
            throw new DomainException("A página de origem do marco deve ser maior que zero e só vale com o trecho de origem.");
        }

        return new Milestone(
            Guard.NotEmpty(noteVersionId, "Versão do marco"),
            Guard.NotDefault(date, "Data do marco"),
            Guard.Defined(type, "Tipo do marco"),
            Guard.NotBlank(description, "Descrição do marco"),
            excerpt)
        {
            SourcePage = sourcePage,
        };
    }

    // Manutenção (T-703): move o marco para outra versão (junção de duplicatas), sem alterar o conteúdo
    public void MoveToVersion(Guid noteVersionId)
    {
        NoteVersionId = Guard.NotEmpty(noteVersionId, "Versão do marco");
    }

    // Correção manual: valida tudo antes de alterar e preserva o trecho de origem
    public void Correct(DateOnly date, MilestoneType type, string description)
    {
        DateOnly validDate = Guard.NotDefault(date, "Data do marco");
        MilestoneType validType = Guard.Defined(type, "Tipo do marco");
        string validDescription = Guard.NotBlank(description, "Descrição do marco");

        Date = validDate;
        Type = validType;
        Description = validDescription;
        IsManuallyCorrected = true;
    }
}
