using NtRadar.Application.Common;
using NtRadar.Application.Interfaces;
using NtRadar.Domain.Common;
using NtRadar.Domain.Entities;
using NtRadar.Domain.Services;

namespace NtRadar.Application.Features.TechnicalNotes;

// Cadastro manual de NT, versões e marcos (T-104) e consulta dos marcos vigentes (MilestoneTimeline)
//
// Unicidade checada aqui (e não só no banco): o índice único citext e o NULLS NOT DISTINCT só existem no PostgreSQL,
// e a mensagem ao usuário precisa ser clara. Entre a checagem e a gravação ainda há uma janela de concorrência;
// nela o índice único do banco recusa a segunda gravação e o IUnitOfWork a traduz para ConflictException.
// Erros: DomainException para regra violada; NotFoundException para Id/código inexistente;
// ConflictException para duplicidade (na pré-checagem ou, na janela de concorrência, vinda do IUnitOfWork).
public sealed class TechnicalNoteService(
    ICategoryRepository categories,
    ITechnicalNoteRepository notes,
    INoteVersionRepository versions,
    IMilestoneRepository milestones,
    IUnitOfWork unitOfWork)
{
    // NT nova + primeira versão em uma gravação só (sem hash do PDF: cadastro manual)
    public async Task<RegisteredTechnicalNote> RegisterAsync(RegisterTechnicalNoteCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (string.IsNullOrWhiteSpace(command.CategoryCode))
        {
            throw new DomainException("Código da categoria é obrigatório.");
        }

        string categoryCode = command.CategoryCode.Trim().ToUpperInvariant();
        Category category = await categories.GetByCodeAsync(categoryCode, cancellationToken)
            ?? throw new NotFoundException($"Categoria {categoryCode} não encontrada.");

        // As entidades validam e normalizam os campos antes de qualquer consulta de duplicidade
        TechnicalNote note = TechnicalNote.Create(command.Number, command.Title, category.Id);
        NoteVersion version = NoteVersion.Create(note.Id, command.Version, command.PublishedOn, ParsePdfUrl(command.PdfUrl), pdfSha256: null);

        if (await notes.NumberExistsAsync(category.Id, note.Number, cancellationToken))
        {
            throw new ConflictException(ConflictMessages.TechnicalNoteNumber);
        }

        notes.Add(note);
        versions.Add(version);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new RegisteredTechnicalNote(note.Id, version.Id);
    }

    // Versão repetida é recusada: o MilestoneTimeline não aceita versões repetidas da mesma NT
    public async Task<NoteVersionDto> AddVersionAsync(AddNoteVersionCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        TechnicalNote note = await GetNoteAsync(command.TechnicalNoteId, cancellationToken);

        // NoteVersion.Create grava a versão canônica (NoteVersionNumber); a versão já gravada (dado antigo) também é
        // canonicalizada na comparação, para "1.0" e "1.00" contarem como a mesma
        NoteVersion version = NoteVersion.Create(note.Id, command.Version, command.PublishedOn, ParsePdfUrl(command.PdfUrl), pdfSha256: null);
        IReadOnlyList<NoteVersion> existing = await versions.ListByNoteAsync(note.Id, cancellationToken);

        string? canonical = NoteVersionNumber.Canonicalize(version.Version);
        if (existing.Any(other => string.Equals(NoteVersionNumber.Canonicalize(other.Version), canonical, StringComparison.Ordinal)))
        {
            throw new ConflictException(ConflictMessages.NoteVersion);
        }

        versions.Add(version);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return NoteVersionDto.From(version);
    }

    // Marco cadastrado à mão: sem trecho de origem do PDF
    public async Task<MilestoneDto> AddMilestoneAsync(AddMilestoneCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        NoteVersion version = await versions.GetByIdAsync(command.NoteVersionId, cancellationToken)
            ?? throw new NotFoundException($"Versão {command.NoteVersionId} não encontrada.");

        Milestone milestone = Milestone.Create(version.Id, command.Date, command.Type, command.Description, sourceExcerpt: null);

        milestones.Add(milestone);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return MilestoneDto.From(milestone);
    }

    // Milestone.Correct valida tudo antes de alterar; se falhar, nada é gravado
    public async Task<MilestoneDto> CorrectMilestoneAsync(CorrectMilestoneCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        Milestone milestone = await milestones.GetByIdAsync(command.MilestoneId, cancellationToken)
            ?? throw new NotFoundException($"Marco {command.MilestoneId} não encontrado.");

        milestone.Correct(command.Date, command.Type, command.Description);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return MilestoneDto.From(milestone);
    }

    // Marcos que valem no Cronograma para a NT (a versão mais recente que decide substitui as anteriores)
    public async Task<IReadOnlyList<MilestoneDto>> GetEffectiveMilestonesAsync(Guid technicalNoteId, CancellationToken cancellationToken = default)
    {
        TechnicalNote note = await GetNoteAsync(technicalNoteId, cancellationToken);

        IReadOnlyList<NoteVersion> noteVersions = await versions.ListByNoteAsync(note.Id, cancellationToken);
        if (noteVersions.Count == 0)
        {
            return [];
        }

        Guid[] versionIds = noteVersions.Select(version => version.Id).ToArray();
        IReadOnlyList<Milestone> noteMilestones = await milestones.ListByVersionsAsync(versionIds, cancellationToken);

        return MilestoneTimeline.Effective(noteVersions, noteMilestones)
            .Select(MilestoneDto.From)
            .ToList();
    }

    private async Task<TechnicalNote> GetNoteAsync(Guid technicalNoteId, CancellationToken cancellationToken)
    {
        return await notes.GetByIdAsync(technicalNoteId, cancellationToken)
            ?? throw new NotFoundException($"NT {technicalNoteId} não encontrada.");
    }

    // Texto do formulário -> Uri absoluta; o esquema (só http/https) é validado pela NoteVersion
    private static Uri ParsePdfUrl(string? pdfUrl)
    {
        if (!Uri.TryCreate(pdfUrl?.Trim(), UriKind.Absolute, out Uri? uri))
        {
            throw new DomainException("URL do PDF deve ser uma URL absoluta http ou https.");
        }

        return uri;
    }
}
