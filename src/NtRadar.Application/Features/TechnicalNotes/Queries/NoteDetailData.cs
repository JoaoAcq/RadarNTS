using NtRadar.Application.Features.Categories;
using NtRadar.Domain.Entities;

namespace NtRadar.Application.Features.TechnicalNotes.Queries;

// Dados do Detalhe lidos sem rastreamento: a NT, a categoria, todas as versões e todos os marcos delas
public sealed record NoteDetailData(TechnicalNote Note, CategoryDto Category, IReadOnlyList<NoteVersion> Versions, IReadOnlyList<Milestone> Milestones)
{
    // F-002: NTs de outras categorias com alguma versão de mesmo PDF (NT conjunta)
    public IReadOnlyList<RelatedNoteDto> RelatedNotes { get; init; } = [];
}
