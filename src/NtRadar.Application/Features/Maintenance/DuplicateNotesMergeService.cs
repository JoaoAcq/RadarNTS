using Microsoft.Extensions.Logging;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;

namespace NtRadar.Application.Features.Maintenance;

// Manutenção (T-703): junta versões e NTs duplicadas já gravadas e regrava as versões na forma canônica.
//
// Por categoria, sobre um retrato só de leitura:
// 1. versões com Version diferente de NoteVersionNumber.Canonicalize são regravadas (sem tocar hash nem análise);
// 2. duplicatas da mesma versão: (a) mesma NT e mesma versão canônica; (b) mesmo hash de PDF (não nulo) em NTs/versões
//    diferentes da categoria. Em cada grupo fica a versão com análise concluída, senão a com mais marcos, senão a mais
//    antiga; os marcos manuais da duplicata passam para a mantida (só se ela não tem marco do mesmo tipo e data) e as
//    análises, marcos e a versão da duplicata são apagados;
// 3. NT duplicada que ficou sem versões: acompanhamentos e anotações vão para a NT mantida (se o usuário já acompanha
//    as duas, vale o status da mantida e só as anotações passam) e a NT vazia é apagada. Nunca se apaga NT com versões.
// Travas: categoria ignorada quando há mais junções que o limite; sem Force, junção ignorada (e relatada) quando a
// duplicata tem marcos manuais ou há acompanhamentos de usuários a juntar. Dry run planeja e relata sem gravar.
// Um SaveChanges por grupo; a falha de um grupo não interrompe os demais.
public sealed class DuplicateNotesMergeService(
    IDuplicateNotesRepository repository,
    IUnitOfWork unitOfWork,
    ILogger<DuplicateNotesMergeService> logger)
{
    public async Task<DuplicateNotesMergeSummary> RunAsync(
        bool dryRun,
        DuplicateNotesMergeOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new DuplicateNotesMergeOptions();
        List<CategoryMergeResult> results = [];
        foreach (string categoryCode in await repository.ListCategoryCodesAsync(cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            results.Add(await MergeCategoryAsync(categoryCode, dryRun, options, cancellationToken));
        }

        DuplicateNotesMergeSummary summary = new(dryRun, results);
        logger.LogInformation(
            "Junção de duplicatas concluída (dry run: {DryRun}): {Canonicalized} versões regravadas, {Merged} versões juntadas, {Notes} NTs apagadas.",
            dryRun,
            summary.TotalCanonicalized,
            summary.TotalMergedVersions,
            summary.TotalDeletedNotes);
        return summary;
    }

    private async Task<CategoryMergeResult> MergeCategoryAsync(
        string categoryCode,
        bool dryRun,
        DuplicateNotesMergeOptions options,
        CancellationToken cancellationToken)
    {
        DuplicateNotesSnapshot snapshot = await repository.GetSnapshotAsync(categoryCode, cancellationToken);
        Plan plan = BuildPlan(snapshot);

        int plannedMerges = plan.Groups.Sum(group => group.Duplicates.Count);
        int plannedNoteDeletions = plan.Groups.Sum(group => group.EmptiedNotes.Count);
        int plannedCanonicalizations = plan.Singles.Count + plan.Groups.Count(group => group.CanonicalizeKeeper);
        List<string> details = plan.Describe();

        logger.LogInformation(
            "Categoria {CategoryCode}: {Canonicalizations} versões a regravar, {Merges} versões duplicadas a juntar, {Notes} NTs a apagar.",
            categoryCode,
            plannedCanonicalizations,
            plannedMerges,
            plannedNoteDeletions);

        if (plannedMerges > options.MaxMerges)
        {
            string reason = $"{plannedMerges} junções excedem o limite de {options.MaxMerges} (use --max-merges)";
            logger.LogWarning("Categoria {CategoryCode} ignorada, nada será alterado: {Reason}.", categoryCode, reason);
            return new CategoryMergeResult(categoryCode, plannedCanonicalizations, plannedMerges, plannedNoteDeletions, 0, 0, 0, 0, reason, [], details);
        }

        List<string> skippedMerges = [];
        List<MergeGroup> runnable = [];
        foreach (MergeGroup group in plan.Groups)
        {
            string? blocked = options.Force ? null : group.BlockingReason;
            if (blocked is null)
            {
                runnable.Add(group);
            }
            else
            {
                skippedMerges.Add(blocked);
                logger.LogWarning("Junção ignorada: {Reason}.", blocked);
            }
        }

        int canonicalized = 0;
        int merged = 0;
        int deletedNotes = 0;
        int failed = 0;
        if (!dryRun)
        {
            foreach (MergeGroup group in runnable)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    GroupOutcome outcome = await ExecuteGroupAsync(group, options.Force, cancellationToken);
                    if (outcome.SkippedReason is not null)
                    {
                        skippedMerges.Add(outcome.SkippedReason);
                        logger.LogWarning("Junção ignorada: {Reason}.", outcome.SkippedReason);
                        continue;
                    }

                    canonicalized += outcome.Canonicalized;
                    merged += outcome.MergedVersions;
                    deletedNotes += outcome.DeletedNotes;
                }
                catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
                {
                    failed++;
                    logger.LogError(exception, "Falha ao juntar o grupo da versão mantida {Keeper}; os demais seguem.", group.Describe());
                }
            }

            foreach (SingleCanonicalization single in plan.Singles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    VersionMergeData? data = await repository.LoadVersionAsync(single.VersionId, cancellationToken);
                    if (data is not null && data.Version.NormalizeVersion())
                    {
                        await unitOfWork.SaveChangesAsync(cancellationToken);
                        canonicalized++;
                    }
                }
                catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
                {
                    failed++;
                    logger.LogError(exception, "Falha ao regravar a versão da NT {Number}; as demais seguem.", single.NoteNumber);
                }
            }
        }

        return new CategoryMergeResult(
            categoryCode,
            plannedCanonicalizations,
            plannedMerges,
            plannedNoteDeletions,
            canonicalized,
            merged,
            deletedNotes,
            failed,
            null,
            skippedMerges,
            details);
    }

    private async Task<GroupOutcome> ExecuteGroupAsync(MergeGroup group, bool force, CancellationToken cancellationToken)
    {
        VersionMergeData? keeper = await repository.LoadVersionAsync(group.Keeper.Id, cancellationToken);
        if (keeper is null)
        {
            return GroupOutcome.Skip($"{group.Describe()}: a versão a manter não existe mais");
        }

        List<VersionMergeData> duplicates = [];
        foreach (SnapshotVersion duplicate in group.Duplicates)
        {
            VersionMergeData? data = await repository.LoadVersionAsync(duplicate.Id, cancellationToken);
            if (data is not null)
            {
                duplicates.Add(data);
            }
        }

        // Reconfere com a carga rastreada: marcos manuais podem ter surgido depois do retrato
        if (!force && duplicates.Any(data => data.Milestones.Any(milestone => milestone.IsManuallyCorrected)))
        {
            return GroupOutcome.Skip($"{group.Describe()}: duplicata com marcos manuais; use --force para juntar");
        }

        // NTs das duplicatas que ficam sem versões (confere no banco, não no plano)
        List<NoteUserData> emptied = [];
        foreach (IGrouping<Guid, VersionMergeData> byNote in duplicates
            .Where(data => data.Version.TechnicalNoteId != keeper.Version.TechnicalNoteId)
            .GroupBy(data => data.Version.TechnicalNoteId))
        {
            List<Guid> removedIds = byNote.Select(data => data.Version.Id).ToList();
            if (await repository.CountOtherVersionsAsync(byNote.Key, removedIds, cancellationToken) > 0)
            {
                continue;
            }

            NoteUserData? noteData = await repository.LoadNoteUserDataAsync(byNote.Key, cancellationToken);
            if (noteData is not null)
            {
                emptied.Add(noteData);
            }
        }

        NoteUserData? keeperNote = emptied.Count > 0
            ? await repository.LoadNoteUserDataAsync(keeper.Version.TechnicalNoteId, cancellationToken)
            : null;
        List<Tracking> keeperTrackings = keeperNote?.Trackings.ToList() ?? [];
        if (!force && emptied.Any(note => note.Trackings.Any(tracking => keeperTrackings.Any(kept => kept.UserId == tracking.UserId))))
        {
            return GroupOutcome.Skip($"{group.Describe()}: usuários acompanham a NT duplicada e a mantida; use --force para juntar os acompanhamentos");
        }

        bool canonicalized = keeper.Version.NormalizeVersion();

        // Marcos manuais da duplicata passam para a mantida, se ela não tem marco do mesmo tipo e data
        List<Milestone> keeperMilestones = keeper.Milestones.ToList();
        foreach (VersionMergeData duplicate in duplicates)
        {
            foreach (Milestone milestone in duplicate.Milestones)
            {
                if (milestone.IsManuallyCorrected
                    && !keeperMilestones.Any(kept => kept.Type == milestone.Type && kept.Date == milestone.Date))
                {
                    milestone.MoveToVersion(keeper.Version.Id);
                    keeperMilestones.Add(milestone);
                }
                else
                {
                    repository.Remove(milestone);
                }
            }

            foreach (var analysis in duplicate.Analyses)
            {
                repository.Remove(analysis);
            }

            repository.Remove(duplicate.Version);
        }

        foreach (NoteUserData note in emptied)
        {
            foreach (Tracking tracking in note.Trackings)
            {
                Tracking? existing = keeperTrackings.FirstOrDefault(kept => kept.UserId == tracking.UserId);
                if (existing is null)
                {
                    tracking.MoveToNote(keeper.Version.TechnicalNoteId);
                    keeperTrackings.Add(tracking);
                    continue;
                }

                foreach (Annotation annotation in note.Annotations.Where(annotation => annotation.TrackingId == tracking.Id))
                {
                    annotation.MoveToTracking(existing.Id);
                }

                repository.Remove(tracking);
            }

            repository.Remove(note.Note);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Junção feita: {Group}.", group.Describe());
        return new GroupOutcome(null, canonicalized ? 1 : 0, duplicates.Count, emptied.Count);
    }

    // Planejamento sobre o retrato: grupos de duplicatas (união por NT+versão canônica e por hash) e versões soltas a regravar
    private static Plan BuildPlan(DuplicateNotesSnapshot snapshot)
    {
        List<SnapshotVersion> versions = snapshot.Versions.ToList();
        Dictionary<Guid, SnapshotNote> notes = snapshot.Notes.ToDictionary(note => note.Id);
        int[] parent = Enumerable.Range(0, versions.Count).ToArray();

        int Find(int i)
        {
            while (parent[i] != i)
            {
                parent[i] = parent[parent[i]];
                i = parent[i];
            }

            return i;
        }

        void Union(int a, int b) => parent[Find(a)] = Find(b);

        Dictionary<(Guid, string), int> byVersion = [];
        Dictionary<string, int> byHash = [];
        for (int i = 0; i < versions.Count; i++)
        {
            string? canonical = NoteVersionNumber.Canonicalize(versions[i].Version);
            if (canonical is not null && !byVersion.TryAdd((versions[i].TechnicalNoteId, canonical), i))
            {
                Union(i, byVersion[(versions[i].TechnicalNoteId, canonical)]);
            }

            string? hash = versions[i].PdfSha256;
            if (hash is not null && !byHash.TryAdd(hash, i))
            {
                Union(i, byHash[hash]);
            }
        }

        List<MergeGroup> groups = [];
        List<SingleCanonicalization> singles = [];
        HashSet<Guid> removedSoFar = [];
        foreach (IGrouping<int, int> members in Enumerable.Range(0, versions.Count).GroupBy(Find).OrderBy(g => g.Min()))
        {
            List<SnapshotVersion> ordered = members.Select(i => versions[i])
                .OrderByDescending(v => v.HasCompletedAnalysis)
                .ThenByDescending(v => v.MilestoneCount)
                .ThenBy(v => v.PublishedOn)
                .ThenBy(v => v.Id)
                .ToList();
            SnapshotVersion keeper = ordered[0];

            if (ordered.Count == 1)
            {
                if (NoteVersionNumber.Canonicalize(keeper.Version) != keeper.Version)
                {
                    singles.Add(new SingleCanonicalization(keeper.Id, notes[keeper.TechnicalNoteId].Number, keeper.Version));
                }

                continue;
            }

            List<SnapshotVersion> duplicates = ordered.Skip(1).ToList();
            foreach (SnapshotVersion duplicate in duplicates)
            {
                removedSoFar.Add(duplicate.Id);
            }

            List<SnapshotNote> emptied = duplicates
                .Select(duplicate => duplicate.TechnicalNoteId)
                .Where(noteId => noteId != keeper.TechnicalNoteId)
                .Distinct()
                .Where(noteId => versions.Where(v => v.TechnicalNoteId == noteId).All(v => removedSoFar.Contains(v.Id)))
                .Select(noteId => notes[noteId])
                .ToList();

            groups.Add(new MergeGroup(
                keeper,
                duplicates,
                emptied,
                notes[keeper.TechnicalNoteId],
                notes,
                NoteVersionNumber.Canonicalize(keeper.Version) != keeper.Version));
        }

        return new Plan(groups, singles);
    }

    private sealed record Plan(IReadOnlyList<MergeGroup> Groups, IReadOnlyList<SingleCanonicalization> Singles)
    {
        public List<string> Describe()
        {
            List<string> lines = [];
            lines.AddRange(Singles.Select(single => $"NT {single.NoteNumber}: versão '{single.Version}' -> '{NoteVersionNumber.Canonicalize(single.Version)}'"));
            lines.AddRange(Groups.Select(group => group.Describe()));
            return lines;
        }
    }

    private sealed record SingleCanonicalization(Guid VersionId, string NoteNumber, string? Version);

    private sealed record MergeGroup(
        SnapshotVersion Keeper,
        IReadOnlyList<SnapshotVersion> Duplicates,
        IReadOnlyList<SnapshotNote> EmptiedNotes,
        SnapshotNote KeeperNote,
        IReadOnlyDictionary<Guid, SnapshotNote> Notes,
        bool CanonicalizeKeeper)
    {
        // Motivo pelo qual a junção exige --force (null quando não exige), calculado do retrato
        public string? BlockingReason
        {
            get
            {
                List<string> manual = Duplicates
                    .Where(duplicate => duplicate.ManualMilestoneCount > 0)
                    .Select(duplicate => $"NT {Notes[duplicate.TechnicalNoteId].Number} v{duplicate.Version}")
                    .ToList();
                if (manual.Count > 0)
                {
                    return $"{Describe()}: duplicata com marcos manuais ({string.Join(", ", manual)}); use --force para juntar";
                }

                List<string> conflicts = EmptiedNotes
                    .Where(note => note.TrackingUserIds.Any(user => KeeperNote.TrackingUserIds.Contains(user)))
                    .Select(note => $"NT {note.Number}")
                    .ToList();
                if (conflicts.Count > 0)
                {
                    return $"{Describe()}: usuários acompanham a NT duplicada e a mantida ({string.Join(", ", conflicts)}); use --force para juntar os acompanhamentos";
                }

                return null;
            }
        }

        public string Describe()
        {
            string duplicates = string.Join(", ", Duplicates.Select(duplicate => $"NT {Notes[duplicate.TechnicalNoteId].Number} v{duplicate.Version}"));
            string text = $"manter NT {KeeperNote.Number} v{Keeper.Version}, juntar {duplicates}";
            return EmptiedNotes.Count > 0
                ? $"{text}; apagar NT vazia {string.Join(", ", EmptiedNotes.Select(note => note.Number))}"
                : text;
        }
    }

    private sealed record GroupOutcome(string? SkippedReason, int Canonicalized, int MergedVersions, int DeletedNotes)
    {
        public static GroupOutcome Skip(string reason) => new(reason, 0, 0, 0);
    }
}
