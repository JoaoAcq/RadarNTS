namespace NtRadar.Web.Presentation;

// Links vindos da IA ou do portal só viram <a> quando são http(s) absolutos (nada de javascript:, data:, file: etc.)
public static class ExternalLink
{
    public static bool IsSafe(Uri? url) =>
        url is { IsAbsoluteUri: true } && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps);
}
