using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Facturation.Platform.Ipc;
using Facturation.Platform.Logging;

namespace Facturation.Service.Rpc;

/// <summary>
/// Listens on the named pipe and gives every request to the <see cref="RpcDispatcher"/>. Each connected screen is served on its own thread,
/// so a slow or stuck screen never blocks the others. A damaged, oversized or half-sent message just ends that one connection;
/// the server keeps listening. Message bodies are never logged (they hold passwords).
/// </summary>
public sealed class PipeServer : IDisposable
{
    private const int MaxConnections = 32;

    /// <summary>
    /// How many accept loops wait at the same time. Windows refuses a client at once when no pipe instance is waiting, so a burst of
    /// screens (several tills starting together) needs more than one instance ready.
    /// </summary>
    private const int WaitingInstances = 4;
    private const int BufferBytes = 64 * 1024;

    private readonly string _pipeName;
    private readonly RpcDispatcher _dispatcher;
    private readonly ILog _log;
    private readonly CancellationTokenSource _stop = new();
    private readonly List<PipeStream> _connections = new();
    private Task[] _listening;

    /// <summary>Creates the server. Call <see cref="Start"/> to begin listening.</summary>
    public PipeServer(string pipeName, RpcDispatcher dispatcher, ILog log)
    {
        _pipeName = pipeName;
        _dispatcher = dispatcher;
        _log = log;
    }

    /// <summary>
    /// For tests only: when it returns true for a request, the server handles the request fully (so the change IS saved) and then drops the
    /// connection without sending the answer. This reproduces "the reply was lost after the commit" (tests E19 E122). Null in production.
    /// </summary>
    public Func<string, bool> ShouldDropReply { get; set; }

    /// <summary>Begins listening in the background.</summary>
    public void Start()
    {
        _listening = Enumerable.Range(0, WaitingInstances).Select(_ => Task.Factory.StartNew(ListenLoop, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
        _log.Info("Pipe server listening.");
    }

    /// <summary>Stops listening and closes every open connection.</summary>
    public void Stop()
    {
        _stop.Cancel();

        // A thread blocked in WaitForConnection cannot be woken by closing its pipe, so each waiting loop is woken by a throw-away
        // connection; it then sees the stop request and exits.
        for (var i = 0; i < WaitingInstances; i++)
        {
            try
            {
                using var wake = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut);
                wake.Connect(200);
            }
            catch (Exception ex) when (ex is TimeoutException || ex is IOException || ex is UnauthorizedAccessException)
            {
                break; // nobody is waiting any more
            }
        }

        lock (_connections)
        {
            foreach (var connection in _connections.ToArray())
            {
                connection.Dispose();
            }
        }

        try
        {
            if (_listening != null)
            {
                Task.WaitAll(_listening, TimeSpan.FromSeconds(3));
            }
        }
        catch (AggregateException)
        {
            // The listener ends by cancellation; that is the normal way out.
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Stop();
        _stop.Dispose();
    }

    private void ListenLoop()
    {
        while (!_stop.IsCancellationRequested)
        {
            NamedPipeServerStream server = null;
            try
            {
                server = new NamedPipeServerStream(_pipeName, PipeDirection.InOut, MaxConnections, PipeTransmissionMode.Byte,
                    PipeOptions.None, BufferBytes, BufferBytes, PipeSecurityFactory.Create());
                Track(server); // so Stop can wake this thread up by closing the waiting instance
                server.WaitForConnection();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ObjectDisposedException)
            {
                Untrack(server);
                server?.Dispose();
                if (_stop.IsCancellationRequested)
                {
                    return;
                }

                // For example "all pipe instances are busy". Wait a moment and try again; never stop listening.
                _log.Warn("Pipe server could not accept a connection: " + ex.GetType().Name);
                Thread.Sleep(300);
                continue;
            }

            if (_stop.IsCancellationRequested)
            {
                Untrack(server);
                server.Dispose();
                return;
            }

            Serve(server);
        }
    }

    private void Track(PipeStream stream)
    {
        lock (_connections)
        {
            _connections.Add(stream);
        }
    }

    private void Untrack(PipeStream stream)
    {
        if (stream == null)
        {
            return;
        }

        lock (_connections)
        {
            _connections.Remove(stream);
        }
    }

    private void Serve(PipeStream stream)
    {
        // A dedicated thread per screen: serving blocks while it waits for the next request, and the listener must go on accepting.
        var thread = new Thread(() => ServeLoop(stream)) { IsBackground = true, Name = "pipe-connection" };
        thread.Start();
    }

    private void ServeLoop(PipeStream stream)
    {
        try
        {
            while (true)
            {
                var request = MessageFraming.Read(stream);
                if (request == null)
                {
                    return; // the screen closed the connection
                }

                var response = _dispatcher.Handle(request);
                if (ShouldDropReply != null && ShouldDropReply(request))
                {
                    return; // test hook: lose the reply
                }

                MessageFraming.Write(stream, response);
            }
        }
        catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is ObjectDisposedException)
        {
            // A broken, closed or badly formed connection ends THIS connection only.
        }
        finally
        {
            Untrack(stream);
            stream.Dispose();
        }
    }
}
