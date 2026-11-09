using NtRadar.Domain.Common;

namespace NtRadar.Application.Features.Collection;

// Detector de NT/versão nova (T-204): lógica pura, sem I/O
//
// Chave de identidade de uma versão = (CategoryCode, Number, Version):
// - CategoryCode e Number comparados sem diferenciar maiúsculas ("NTC 2025.001" é distinto de "2025.001");
// - Version comparada na forma canônica (NoteVersionNumber.Canonicalize, a mesma que NoteVersion grava: "1.0" = "v1.00");
//   Version nula é um valor válido (igual apenas a outra nula).
//
// Fluxo usado pela coleta (CollectionService, T-205; o hash só existe depois do download):
// 1. Carregar do banco as versões conhecidas (KnownNoteVersion) das categorias coletadas.
// 2. Chamar Classify(publicações, conhecidas): duplicatas do lote são reduzidas a uma (fica a de PublishedOn
//    mais recente, na posição da primeira ocorrência) e cada publicação recebe NewNote, NewVersion ou KnownVersion.
// 3. Baixar o PDF das novas e das KnownVersion cuja URL/data mudou (ou de todas na varredura completa diária)
//    e chamar Resolve(classificação, pdf.Sha256); KnownVersion sem download conta como Unchanged.
// 4. Agir conforme o VersionChange, processando na ordem devolvida:
//    NewNote -> criar NT + versão; NewVersion -> criar versão na NT existente (ou criada no passo anterior);
//    Revised -> NoteVersion.Revise (troca o hash e marca para reanálise);
//    HashRecorded -> NoteVersion.SetPdfHash (só grava o hash, sem reanálise); Unchanged -> ignorar.
// Assim a mesma versão nunca é registrada duas vezes.
public static class VersionChangeDetector
{
    // 1ª etapa: classifica cada publicação pela chave, sem hash, preservando a ordem coletada
    // Uma segunda versão de uma NT nova no mesmo lote sai como NewVersion (a NT é criada pela primeira)
    public static IReadOnlyList<PublicationClassification> Classify(
        IEnumerable<CollectedPublication> collected,
        IEnumerable<KnownNoteVersion> known)
    {
        ArgumentNullException.ThrowIfNull(collected);
        ArgumentNullException.ThrowIfNull(known);

        Dictionary<VersionKey, KnownNoteVersion> knownVersions = new();
        HashSet<NoteKey> knownNotes = new();
        foreach (KnownNoteVersion version in known)
        {
            knownVersions.TryAdd(VersionKey.From(version.CategoryCode, version.Number, version.Version), version);
            knownNotes.Add(NoteKey.From(version.CategoryCode, version.Number));
        }

        // Mesma versão repetida no lote: fica uma só (a de PublishedOn mais recente; no empate, a primeira),
        // para não ser registrada duas vezes
        List<CollectedPublication> batch = collected.ToList();
        Dictionary<VersionKey, CollectedPublication> newestByKey = new();
        foreach (CollectedPublication publication in batch)
        {
            VersionKey versionKey = VersionKey.From(publication.CategoryCode, publication.Number, publication.Version);
            if (!newestByKey.TryGetValue(versionKey, out CollectedPublication? current) || publication.PublishedOn > current.PublishedOn)
            {
                newestByKey[versionKey] = publication;
            }
        }

        HashSet<VersionKey> seenInBatch = new();
        List<PublicationClassification> result = new();
        foreach (CollectedPublication occurrence in batch)
        {
            VersionKey versionKey = VersionKey.From(occurrence.CategoryCode, occurrence.Number, occurrence.Version);
            if (!seenInBatch.Add(versionKey))
            {
                continue;
            }

            CollectedPublication publication = newestByKey[versionKey];

            if (knownVersions.TryGetValue(versionKey, out KnownNoteVersion? knownVersion))
            {
                result.Add(new PublicationClassification(publication, PublicationKeyStatus.KnownVersion, knownVersion));
            }
            else if (knownNotes.Add(NoteKey.From(publication.CategoryCode, publication.Number)))
            {
                // Add devolve true quando o número ainda não existia: a NT é nova (e passa a ser conhecida no lote)
                result.Add(new PublicationClassification(publication, PublicationKeyStatus.NewNote, null));
            }
            else
            {
                result.Add(new PublicationClassification(publication, PublicationKeyStatus.NewVersion, null));
            }
        }

        return result;
    }

    // 2ª etapa: decide a mudança a partir do hash do PDF baixado
    // Versão conhecida sem hash gravado sai como HashRecorded (só grava o hash, sem reanálise)
    public static VersionChange Resolve(PublicationClassification classification, string downloadedSha256)
    {
        ArgumentNullException.ThrowIfNull(classification);
        ArgumentException.ThrowIfNullOrWhiteSpace(downloadedSha256);

        return classification.Status switch
        {
            PublicationKeyStatus.NewNote => VersionChange.NewNote,
            PublicationKeyStatus.NewVersion => VersionChange.NewVersion,
            PublicationKeyStatus.KnownVersion when classification.Known?.Sha256 is null => VersionChange.HashRecorded,
            PublicationKeyStatus.KnownVersion => string.Equals(
                classification.Known?.Sha256, downloadedSha256, StringComparison.OrdinalIgnoreCase)
                ? VersionChange.Unchanged
                : VersionChange.Revised,
            _ => throw new ArgumentOutOfRangeException(nameof(classification), classification.Status, "Status desconhecido."),
        };
    }

    // Chave da NT: categoria e número normalizados para maiúsculas (comparação sem diferenciar caixa)
    private readonly record struct NoteKey(string CategoryCode, string Number)
    {
        public static NoteKey From(string categoryCode, string number)
        {
            return new NoteKey(categoryCode.ToUpperInvariant(), number.ToUpperInvariant());
        }
    }

    // Chave da versão: NoteKey + versão canônica (nula é um valor válido)
    private readonly record struct VersionKey(NoteKey Note, string? Version)
    {
        public static VersionKey From(string categoryCode, string number, string? version)
        {
            return new VersionKey(NoteKey.From(categoryCode, number), NoteVersionNumber.Canonicalize(version));
        }
    }
}
