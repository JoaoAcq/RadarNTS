namespace NtRadar.Application.Common;

// Registro pedido (categoria, NT, versão, marco) não existe; a camada de apresentação mostra a mensagem ao usuário
public sealed class NotFoundException : Exception
{
    public NotFoundException(string message)
        : base(message)
    {
    }
}
