namespace NtRadar.Application.Features.Analysis;

// PDF protegido por senha de abertura: o texto não pode ser extraído sem a senha, que o portal não fornece.
// Não deriva de InvalidDataException (classe selada); quem consome IPdfTextExtractor trata as duas
public sealed class EncryptedPdfException(string message, Exception? innerException = null)
    : Exception(message, innerException);
