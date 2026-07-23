using Renuevo.Presenter.Ffmpeg;
using Xunit;
using Xunit.Abstractions;

namespace Renuevo.Presenter.Tests.Ffmpeg;

// Prueba opcional contra los binarios REALES de FFmpeg/FFprobe (Task 9 del plan de stage 3A).
// A diferencia del resto de la suite -que usa cmd.exe como doble de ffprobe para no depender de
// binarios externos-, esta prueba existe para validar, cuando alguien decida correrla a mano,
// que los argumentos reales que arma MediaProbe.InspectAsync
// (-v error -print_format json -show_format -show_streams <archivo>) funcionan de punta a punta
// contra un ffprobe.exe genuino y un archivo de video real.
//
// No se commitea ningún binario de FFmpeg/FFprobe ni ningún video real al repositorio. Para
// correr esta prueba en una máquina de desarrollo:
//
//   1. Descargar un build estático de FFmpeg para Windows (incluye ffmpeg.exe y ffprobe.exe)
//      desde la página oficial de descargas del proyecto FFmpeg (https://ffmpeg.org/download.html
//      -> sección Windows). Esa página enlaza a los builds estáticos de terceros que el propio
//      proyecto FFmpeg recomienda; no hay un binario oficial "de FFmpeg.org" propiamente dicho.
//   2. Copiar ffprobe.exe (y ffmpeg.exe si se quiere) a la ruta que usa esta app en producción:
//      <carpeta de salida del build>\tools\ffmpeg\ffprobe.exe
//      (esa ruta es exactamente FfmpegTools.FfprobePath; para el proyecto de tests, la carpeta de
//      salida es algo como tests\Renuevo.Presenter.Tests\bin\Release\net10.0-windows\).
//   3. Generar un video fixture pequeño y real con el propio FFmpeg (no hace falta un video "de
//      verdad" grabado con cámara, sólo un archivo real que ffprobe pueda leer), por ejemplo:
//
//        ffmpeg -f lavfi -i testsrc=duration=2:size=64x64:rate=10 ^
//               -f lavfi -i sine=frequency=440:duration=2 -shortest ^
//               tests\Renuevo.Presenter.Tests\Ffmpeg\fixtures\real\sample-clip.mp4
//
//      y guardarlo en RealFixtureVideoPath (ver abajo). Esa carpeta ya está registrada en el
//      .csproj de test (CopyToOutputDirectory) para que, si el archivo existe, se copie a la
//      salida del build igual que el resto de los fixtures.
//   4. Correr sólo esta prueba (no hace falta el filtro para que sea segura, pero así se enfoca):
//
//        dotnet test tests\Renuevo.Presenter.Tests\Renuevo.Presenter.Tests.csproj ^
//          --configuration Release --filter "Category=RequiresRealFfmpeg"
//
// Si ffprobe.exe o el fixture no están presentes (el caso normal en CI y en la mayoría de las
// máquinas de desarrollo), la prueba se saltea de forma explícita -logueando el motivo por
// ITestOutputHelper y retornando sin ejecutar ningún Assert- en lugar de fallar. xunit 2.9.3 (la
// versión fijada en Directory.Packages.props) no ofrece Assert.Skip ni un [Fact(Skip = ...)]
// condicional en tiempo de ejecución (eso llegó recién con xunit v3); el patrón estándar en v2
// para un "skip" dinámico y seguro es justamente este: retornar temprano sin assertions, dejando
// constancia visible del motivo. Así la prueba es segura de dejar en el repo y correr sin ningún
// filtro como parte de la suite completa: nunca falla por ausencia de binarios o fixture.
[Trait("Category", "RequiresRealFfmpeg")]
public sealed class MediaProbeRealFfmpegTests
{
    private static readonly string RealFixtureVideoPath = Path.Combine(
        AppContext.BaseDirectory, "Ffmpeg", "fixtures", "real", "sample-clip.mp4");

    private readonly ITestOutputHelper _output;

    public MediaProbeRealFfmpegTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task InspectAsyncReadsRealFfprobeOutputForRealFixture()
    {
        if (!File.Exists(FfmpegTools.FfprobePath))
        {
            _output.WriteLine(
                $"SKIP: no se encontró ffprobe.exe real en '{FfmpegTools.FfprobePath}'. " +
                "Ver el comentario de encabezado de este archivo para instrucciones de cómo " +
                "obtenerlo y colocarlo ahí.");
            return;
        }

        if (!File.Exists(RealFixtureVideoPath))
        {
            _output.WriteLine(
                $"SKIP: no se encontró el video fixture real en '{RealFixtureVideoPath}'. " +
                "Ver el comentario de encabezado de este archivo para el comando de FFmpeg que " +
                "genera un fixture pequeño válido.");
            return;
        }

        var result = await MediaProbe.InspectAsync(
            FfmpegTools.FfprobePath,
            RealFixtureVideoPath,
            CancellationToken.None);

        Assert.True(result.HasVideo);
        Assert.True(result.HasAudio);
        Assert.InRange(result.DurationSeconds, 1.5, 2.5);
    }
}
