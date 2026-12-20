namespace Soundroom;

internal static class WebArtworkHeaders
{
    internal static bool SafePreview(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 64 * 1024)
            return false;

        string prefix = value.StartsWith("data:image/jpeg;base64,", StringComparison.Ordinal) ? "data:image/jpeg;base64," :
            value.StartsWith("data:image/png;base64,", StringComparison.Ordinal) ? "data:image/png;base64," :
            value.StartsWith("data:image/webp;base64,", StringComparison.Ordinal) ? "data:image/webp;base64," : "";
        if (prefix.Length == 0 || value.Length == prefix.Length)
            return false;

        foreach (char c in value.AsSpan(prefix.Length))
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('+' or '/' or '='))
                return false;
        return true;
    }
}
