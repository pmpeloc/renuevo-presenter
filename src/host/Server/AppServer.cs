using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RenuevoPresenter.Host.Projection;

namespace RenuevoPresenter.Host.Server;

public sealed class AppServer : IAsyncDisposable
{
    private readonly WebApplication _app;

    public Uri BaseUri { get; }

    private AppServer(WebApplication app, Uri baseUri)
    {
        _app = app;
        BaseUri = baseUri;
    }

    public static async Task<AppServer> StartAsync(string wwwroot, int port, ProjectionService? projection = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { WebRootPath = wwwroot });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls($"http://127.0.0.1:{port}");

        var app = builder.Build();
        app.MapGet("/healthz", () => "ok");
        if (projection is not null)
        {
            MapProjection(app, projection);
        }
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.MapFallbackToFile("index.html");

        await app.StartAsync();

        var address = app.Services.GetRequiredService<IServer>().Features
            .Get<IServerAddressesFeature>()!.Addresses.First();
        return new AppServer(app, new Uri(address));
    }

    private sealed record SlideRequest(string Text, string? Reference);
    private sealed record LiveRequest(string Title, string Kind, List<SlideRequest> Slides);
    private sealed record IndexRequest(int Index);
    private sealed record ToggleRequest(bool On);

    private static void MapProjection(WebApplication app, ProjectionService projection)
    {
        app.MapPost("/api/projection/live", (LiveRequest request) =>
        {
            projection.SetLive(new LiveItem(request.Title, request.Kind,
                request.Slides.Select(s => new SlideData(s.Text, s.Reference)).ToList()));
            return Results.Ok();
        });
        app.MapPost("/api/projection/next", () => { projection.Next(); return Results.Ok(); });
        app.MapPost("/api/projection/prev", () => { projection.Prev(); return Results.Ok(); });
        app.MapPost("/api/projection/goto", (IndexRequest request) => { projection.GoTo(request.Index); return Results.Ok(); });
        app.MapPost("/api/projection/black", (ToggleRequest request) => { projection.SetBlack(request.On); return Results.Ok(); });
        app.MapPost("/api/projection/clear", (ToggleRequest request) => { projection.SetClear(request.On); return Results.Ok(); });
        app.MapPost("/api/projection/display", (DisplaySettings display) => { projection.SetDisplay(display); return Results.Ok(); });

        app.UseWebSockets();
        app.Map("/ws", async context =>
        {
            if (!context.WebSockets.IsWebSocketRequest)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            await PumpStateAsync(socket, projection, context.RequestAborted);
        });
    }

    private static async Task PumpStateAsync(WebSocket socket, ProjectionService projection, CancellationToken aborted)
    {
        var channel = Channel.CreateUnbounded<ProjectionState>();
        void OnChanged(ProjectionState state) => channel.Writer.TryWrite(state);
        projection.Changed += OnChanged;
        channel.Writer.TryWrite(projection.State);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(aborted);
        _ = Task.Run(async () =>
        {
            var buffer = new byte[1024];
            try
            {
                while (true)
                {
                    var result = await socket.ReceiveAsync(buffer, cts.Token);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        break;
                    }
                }
            }
            catch
            {
                // desconexión abrupta del cliente: solo termina el bombeo
            }
            cts.Cancel();
        }, CancellationToken.None);

        try
        {
            await foreach (var state in channel.Reader.ReadAllAsync(cts.Token))
            {
                var payload = JsonSerializer.SerializeToUtf8Bytes(state, JsonSerializerOptions.Web);
                await socket.SendAsync(payload, WebSocketMessageType.Text, endOfMessage: true, cts.Token);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            projection.Changed -= OnChanged;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
