using System.Text;
using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Enums;

namespace NtRadar.Domain.Services;

// Regra da T-102: os marcos de uma versão nova substituem os da anterior no Cronograma
// O histórico é preservado (versões e marcos antigos não são apagados); esta regra só decide quais marcos valem para a NT
//
// Marcos vigentes: percorre as versões da mais recente para a mais antiga e para na primeira que decide:
// - "Mais recente" = maior PublishedOn; no empate, maior Version em comparação ordinal (versão nula é a mais antiga)
// - Versão com marcos (gerados pela IA ou cadastrados à mão, em qualquer estado de análise) decide: valem os marcos dela
//   e nenhum marco de versão anterior é devolvido
// - Versão com análise concluída (Completed) e sem marcos também decide: a IA concluiu que não há datas,
//   então o Cronograma fica sem marcos para a NT (os da versão anterior seriam obsoletos)
// - Exceção (review da T-303): versão concluída com RequiresMilestoneReview (a IA devolveu marcos, mas nenhum trecho foi
//   achado no PDF) e sem marcos não decide: é tratada como Pending e os marcos da versão anterior continuam vigentes
// - Versão sem marcos e com análise Pending, InProgress ou Failed não decide: os marcos da versão anterior
//   continuam vigentes até a análise terminar, para o Cronograma não ficar vazio por falta de análise
// - Marcos corrigidos à mão seguem a mesma regra: a correção vale para a versão em que foi feita,
//   e uma versão mais nova com marcos a substitui (a correção fica no histórico, fora do Cronograma)
// - Dentro da versão vigente não há duplicados: mesmo Type + Date + Description normalizada (sem espaços extras e sem
//   diferenciar caixa) contam como um marco só; entre duplicados prevalece o corrigido à mão, senão o primeiro informado
public static class MilestoneTimeline
{
    // versions: todas as versões de UMA NT; milestones: os marcos dessas versões (qualquer ordem)
    // Devolve os marcos vigentes ordenados por Date e Type
    public static IReadOnlyList<Milestone> Effective(IEnumerable<NoteVersion> versions, IEnumerable<Milestone> milestones)
    {
        ArgumentNullException.ThrowIfNull(versions);
        ArgumentNullException.ThrowIfNull(milestones);

        List<NoteVersion> versionList = versions.ToList();
        List<Milestone> milestoneList = milestones.ToList();

        EnsureSingleNote(versionList);
        EnsureUniqueVersions(versionList);

        HashSet<Guid> versionIds = versionList.Select(version => version.Id).ToHashSet();

        if (milestoneList.Any(milestone => !versionIds.Contains(milestone.NoteVersionId)))
        {
            throw new DomainException("Há marcos de uma versão que não foi informada.");
        }

        ILookup<Guid, Milestone> milestonesByVersion = milestoneList.ToLookup(milestone => milestone.NoteVersionId);

        NoteVersion? effectiveVersion = versionList
            .OrderByDescending(version => version.PublishedOn)
            .ThenByDescending(version => version.Version, StringComparer.Ordinal)
            .FirstOrDefault(version => milestonesByVersion[version.Id].Any()
                || (version.AnalysisStatus == AnalysisStatus.Completed && !version.RequiresMilestoneReview));

        // Nenhuma versão decidiu, ou a que decidiu foi concluída sem marcos
        if (effectiveVersion is null)
        {
            return [];
        }

        return milestonesByVersion[effectiveVersion.Id]
            .GroupBy(DuplicateKey.From)
            .Select(duplicates => duplicates.FirstOrDefault(milestone => milestone.IsManuallyCorrected) ?? duplicates.First())
            .OrderBy(milestone => milestone.Date)
            .ThenBy(milestone => milestone.Type)
            .ToList();
    }

    private static void EnsureSingleNote(List<NoteVersion> versions)
    {
        if (versions.Select(version => version.TechnicalNoteId).Distinct().Count() > 1)
        {
            throw new DomainException("As versões informadas pertencem a NTs diferentes.");
        }
    }

    // Duas versões com o mesmo número deixariam a escolha da vigente ambígua (o detector da T-204 não as registra)
    // Version já vem na forma canônica da NoteVersion (NoteVersionNumber.Canonicalize: "1.0" e "v1.00" são a mesma);
    // duas versões nulas também contam como repetidas
    private static void EnsureUniqueVersions(List<NoteVersion> versions)
    {
        if (versions.Select(version => version.Version).Distinct(StringComparer.Ordinal).Count() != versions.Count)
        {
            throw new DomainException("Há versões repetidas para a mesma NT.");
        }
    }

    // Chave de duplicidade: tipo, data e descrição sem espaços extras, em maiúsculas
    private readonly record struct DuplicateKey(MilestoneType Type, DateOnly Date, string Description)
    {
        public static DuplicateKey From(Milestone milestone)
        {
            return new DuplicateKey(milestone.Type, milestone.Date, NormalizeDescription(milestone.Description));
        }

        private static string NormalizeDescription(string description)
        {
            StringBuilder builder = new(description.Length);

            foreach (string word in description.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                if (builder.Length > 0)
                {
                    builder.Append(' ');
                }

                builder.Append(word);
            }

            return builder.ToString().ToUpperInvariant();
        }
    }
}
