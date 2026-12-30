using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// The part of websocket-sharp that LiveSplit Server uses, on .NET's own implementation. The original needs Delegate.BeginInvoke, which
// .NET no longer has, for messages that arrive right after connecting, and closes the connection instead.
namespace WebSocketSharp
{
    public class MessageEventArgs(string data) : EventArgs { public string Data { get; } = data; }
}

namespace WebSocketSharp.Server
{
    public abstract class WebSocketBehavior
    {
        internal WebSocket Socket;
        private readonly object sending = new();

        protected abstract void OnMessage(MessageEventArgs e);
        internal void Receive(string text) => OnMessage(new MessageEventArgs(text));

        protected void Send(string text)
        {
            lock (sending)
            {
                try { Socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, CancellationToken.None).GetAwaiter().GetResult(); }
                catch (Exception e) when (e is WebSocketException or IOException or ObjectDisposedException or InvalidOperationException) { }   // the client is gone
            }
        }
    }

    public sealed class WebSocketServer(int port)
    {
        private const int MaximumMessage = 1 << 20, MaximumHeader = 16384;
        private readonly TcpListener listener = new(IPAddress.Any, port);
        private readonly ConcurrentDictionary<TcpClient, WebSocket> clients = [];
        private readonly CancellationTokenSource stopping = new();
        private string path;
        private Func<WebSocketBehavior> create;

        public void AddWebSocketService<T>(string servicePath, Func<T> creator) where T : WebSocketBehavior => (path, create) = (servicePath, () => creator());

        public void Start()
        {
            listener.Start();
            _ = Task.Run(Accept);
        }

        public void Stop()
        {
            if (stopping.IsCancellationRequested) return;
            stopping.Cancel();
            listener.Stop();
            foreach ((TcpClient client, WebSocket socket) in clients)
            {
                try { socket?.CloseOutputAsync(WebSocketCloseStatus.EndpointUnavailable, null, CancellationToken.None).Wait(200); } catch (AggregateException) { }
                client.Dispose();
            }
        }

        private async Task Accept()
        {
            while (true)
            {
                TcpClient client;
                try { client = await listener.AcceptTcpClientAsync(stopping.Token); }
                catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { return; }
                catch (SocketException) when (!stopping.IsCancellationRequested) { continue; }
                catch (SocketException) { return; }
                _ = Task.Run(() => Serve(client));
            }
        }

        private async Task Serve(TcpClient client)
        {
            clients[client] = null;
            try
            {
                if (stopping.IsCancellationRequested) return;
                client.NoDelay = true;
                NetworkStream stream = client.GetStream();
                if (!await Handshake(stream)) return;
                // The answer has been sent, but nothing has been read beyond the request.
                using WebSocket socket = WebSocket.CreateFromStream(stream, new WebSocketCreationOptions { IsServer = true, KeepAliveInterval = TimeSpan.FromSeconds(30) });
                clients[client] = socket;
                WebSocketBehavior behavior = create();
                behavior.Socket = socket;
                var message = new MemoryStream();
                var buffer = new byte[4096];
                while (true)
                {
                    WebSocketReceiveResult r = await socket.ReceiveAsync(buffer, CancellationToken.None);
                    if (r.MessageType == WebSocketMessageType.Close)
                    {
                        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
                        return;
                    }

                    message.Write(buffer, 0, r.Count);
                    if (message.Length > MaximumMessage) return;
                    if (!r.EndOfMessage) continue;
                    string text = Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
                    message.SetLength(0);
                    behavior.Receive(text);
                }
            }
            catch (Exception e) when (e is WebSocketException or IOException or ObjectDisposedException or SocketException or InvalidOperationException) { }   // disconnected
            finally
            {
                clients.TryRemove(client, out _);
                client.Dispose();
            }
        }

        private async Task<bool> Handshake(NetworkStream stream)
        {
            // Byte by byte, as whatever follows the request already belongs to the WebSocket.
            var request = new StringBuilder();
            var one = new byte[1];
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stopping.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            while (request.Length < 4 || request[^1] != '\n' || request[^2] != '\r' || request[^3] != '\n')
            {
                try { if (request.Length > MaximumHeader || await stream.ReadAsync(one, timeout.Token) == 0) return false; }
                catch (OperationCanceledException) { return false; }
                request.Append((char)one[0]);
            }

            string[] lines = request.ToString().Split("\r\n");
            string[] first = lines[0].Split(' ');
            string key = null;
            foreach (string line in lines)
            {
                if (line.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase)) key = line[18..].Trim();
            }

            string answer = first.Length < 3 || first[0] != "GET" || key == null ? "400 Bad Request"
                : first[1].Split('?')[0].TrimEnd('/') != path ? "404 Not Found" : null;
            if (answer != null)
            {
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {answer}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));
                return false;
            }

            string accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: {accept}\r\n\r\n"));
            return true;
        }
    }
}
