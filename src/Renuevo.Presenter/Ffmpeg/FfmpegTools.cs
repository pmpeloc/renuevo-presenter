using System;
using System.IO;

namespace Renuevo.Presenter.Ffmpeg;

public static class FfmpegTools
{
    public static string FfmpegPath { get; } =
        Path.Combine(AppContext.BaseDirectory, "tools", "ffmpeg", "ffmpeg.exe");

    public static string FfprobePath { get; } =
        Path.Combine(AppContext.BaseDirectory, "tools", "ffmpeg", "ffprobe.exe");
}
