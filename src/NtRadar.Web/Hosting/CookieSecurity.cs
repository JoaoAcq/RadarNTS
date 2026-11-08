using Microsoft.AspNetCore.Http;

namespace NtRadar.Web.Hosting;

public static class CookieSecurity
{
    public const string SecureAlwaysKey = "Cookies:SecureAlways";

    public static CookieSecurePolicy Resolve(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        return bool.TryParse(configuration[SecureAlwaysKey], out bool secureAlways) && secureAlways ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
    }
}
