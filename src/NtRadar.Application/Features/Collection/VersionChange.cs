namespace NtRadar.Application.Features.Collection;

// Resultado final do detector, depois de comparar o hash do PDF baixado
public enum VersionChange
{
    // Criar a NT e a sua primeira versão
    NewNote,

    // Criar a versão na NT existente
    NewVersion,

    // Mesma chave com PDF diferente (ex.: "v.1.03 - Corrigido"): atualizar o hash da versão existente
    // e marcar para reanálise (NoteVersion.Revise); nunca criar uma versão nova
    Revised,

    // Versão conhecida sem hash gravado (ex.: cadastro manual): só gravar o hash (NoteVersion.SetPdfHash),
    // sem reanálise, para não sobrescrever marcos corrigidos à mão
    HashRecorded,

    // Mesma chave e mesmo hash: nada a fazer
    Unchanged,
}
