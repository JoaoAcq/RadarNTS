namespace NtRadar.Application.Features.Collection;

// Resultado da 1ª etapa do detector: classificação pela chave (categoria, número, versão), sem hash
public enum PublicationKeyStatus
{
    // Número desconhecido na categoria: a NT ainda não existe
    NewNote,

    // Número conhecido, versão desconhecida: versão nova de uma NT existente
    NewVersion,

    // Chave já gravada: depende do hash do PDF para saber se é revisão ou se não mudou
    KnownVersion,
}
