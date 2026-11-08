using NtRadar.Application.Common;
using NtRadar.Domain.Common;

namespace NtRadar.Web.Presentation;

// Mensagem em português para mostrar quando uma ação de revisão falha. Devolve null para erro inesperado:
// aí a tela mostra o texto genérico e registra o erro no log (o detalhe técnico não vai para o usuário)
public static class ReviewErrorMessage
{
    public const string Unexpected = "Não foi possível concluir a operação agora. Tente novamente em instantes.";

    private const string ReloadHint = " Recarregue a página e tente de novo.";

    public static string? For(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        return exception switch
        {
            // Conflito: o dado mudou desde que a tela o leu; sempre orienta a recarregar
            ConflictException conflict => WithReloadHint(conflict.Message),
            NotFoundException or DomainException => exception.Message,
            UnauthorizedAccessException => "Entre na sua conta para revisar os marcos.",
            _ => null
        };
    }

    private static string WithReloadHint(string message) =>
        message.Contains("recarregue", StringComparison.OrdinalIgnoreCase) ? message : message + ReloadHint;
}
