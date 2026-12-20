namespace RimLang.Web;

internal static class LocalRequest
{
    public static Task InvokeAsync(HttpContext context, RequestDelegate next, string host)
    {
        HttpRequest request = context.Request;
        var authority = new HostString(host, context.Connection.LocalPort);
        if (!request.Host.Equals(authority))
            return RejectAsync(context, StatusCodes.Status400BadRequest);

        string origin = $"{request.Scheme}://{authority}";
        string socketScheme = request.IsHttps ? "wss" : "ws";
        bool originRequired = request.Headers.ContainsKey("Upgrade")
            || (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method));
        if ((originRequired || request.Headers.ContainsKey("Origin"))
            && !string.Equals(request.Headers.Origin.ToString(), origin, StringComparison.OrdinalIgnoreCase))
        {
            return RejectAsync(context, StatusCodes.Status403Forbidden);
        }

        IHeaderDictionary headers = context.Response.Headers;
        headers.ContentSecurityPolicy =
            $"default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; " +
            $"connect-src 'self' {socketScheme}://{authority}; frame-ancestors 'none'; base-uri 'self'; form-action 'self'; object-src 'none'";
        headers["Referrer-Policy"] = "no-referrer";
        headers.XContentTypeOptions = "nosniff";
        if (request.Path == "/" || request.Path == "/launch" || request.Path == "/session")
            headers.CacheControl = "no-store";

        return next(context);
    }

    private static Task RejectAsync(HttpContext context, int statusCode)
    {
        context.Response.StatusCode = statusCode;
        return Task.CompletedTask;
    }
}
