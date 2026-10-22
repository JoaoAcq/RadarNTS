namespace NtRadar.Application.Features.Collection;

// Resultado final do detector, depois de comparar o hash do PDF baixado
public enum VersionChange
{
    // Criar a NT e a sua primeira versão
    NewNote,

    // Criar a versão na NT existente
    NewVersion,

    // Mesma chave com PDF diferente (ex.: "v.1.03 - Corrigido"): atualizar o hash da versão existente
    // e marcar para reanálise; nunca criar uma versão nova
    Revised,

    // Mesma chave e mesmo hash: nada a fazer
    Unchanged,
}
