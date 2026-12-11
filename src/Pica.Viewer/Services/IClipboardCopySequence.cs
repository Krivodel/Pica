namespace Pica.Viewer.Services;

internal interface IClipboardCopySequence
{
    long Advance();
    long Read();
}
