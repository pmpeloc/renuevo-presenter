using System.Net;
using System.Net.Sockets;
using RenuevoPresenter.Host.Sync;

namespace RenuevoPresenter.Host.Tests.Sync;

public class SupabaseTransportTests
{
    [Fact]
    public async Task UploadFile_OutlastsTheApiTimeout()
    {
        // un video de 46 MB tardó 91 s en subir; con el timeout de la API (20 s) la sync
        // quedaba en "Sin conexión" para siempre y salteaba el resto del ciclo
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        var server = Task.Run(async () =>
        {
            var context = await listener.GetContextAsync();
            await context.Request.InputStream.CopyToAsync(Stream.Null);
            await Task.Delay(TimeSpan.FromSeconds(1.5)); // subida lenta
            context.Response.StatusCode = 200;
            context.Response.Close();
        });
        var file = Path.GetTempFileName();
        await File.WriteAllBytesAsync(file, new byte[1024]);
        using var transport = new SupabaseTransport($"http://127.0.0.1:{port}", "anon", () => "code",
            apiTimeout: TimeSpan.FromSeconds(0.5));

        await transport.UploadFileAsync("media", "video.mp4", file);

        await server;
        File.Delete(file);
    }
}
