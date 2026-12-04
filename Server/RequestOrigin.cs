internal static class RequestOrigin
{
    public static bool Matches(HttpRequest request, string? origin)
    {
        return Uri.TryCreate(origin, UriKind.Absolute, out var source)
            && Uri.TryCreate($"{request.Scheme}://{request.Host.ToUriComponent()}", UriKind.Absolute, out var target)
            && source.AbsolutePath == "/" && source.Query.Length == 0 && source.Fragment.Length == 0 && source.UserInfo.Length == 0
            && string.Equals(source.Scheme, target.Scheme, StringComparison.OrdinalIgnoreCase)
            && string.Equals(source.IdnHost, target.IdnHost, StringComparison.OrdinalIgnoreCase)
            && source.Port == target.Port;
    }
}
