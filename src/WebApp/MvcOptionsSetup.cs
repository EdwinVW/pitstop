using Microsoft.AspNetCore.Mvc;

namespace Pitstop.WebApp;

public static class MvcOptionsSetup
{
    /// <summary>
    /// Validate the antiforgery token on every unsafe request (POST, PUT, ...). The form tag helper adds the
    /// token to every form, so no per-action [ValidateAntiForgeryToken] is needed.
    /// </summary>
    public static void Configure(MvcOptions options)
    {
        options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    }
}
