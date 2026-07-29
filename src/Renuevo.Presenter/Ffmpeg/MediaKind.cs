using System.IO;
using System.Linq;

namespace Renuevo.Presenter.Ffmpeg;

// The only place that distinguishes an image from a video: everywhere else (MediaImporter,
// MediaNormalizationQueue) asks this instead of re-checking extensions by hand.
internal static class MediaKind
{
    private static readonly string[] ImageExtensions = [".jpg", ".jpeg", ".png"];

    public static bool IsImagePath(string path) =>
        ImageExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());
}
