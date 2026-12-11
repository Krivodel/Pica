namespace Pica.Viewer.Services;

internal readonly record struct ClipboardCopyStamp(long Version)
{
    internal bool CanReplace(long latestVersion)
    {
        return latestVersion == Version;
    }
}
