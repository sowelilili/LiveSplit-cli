using System.Threading;

namespace LiveSplit.Server;

/// <summary>
/// Connections abort their thread when they are closed, which would end the whole program on modern .NET. It's enough
/// that they close the stream right after, as that ends the loop. Takes precedence over System.Threading.Thread.
/// </summary>
public sealed class Thread(ThreadStart start)
{
    private readonly System.Threading.Thread thread = new(() =>
    {
        // It is started before anyone listens to the connection. The first command would get lost if it's already there.
        System.Threading.Thread.Sleep(50);
        start();
    })
    { IsBackground = true, Name = "Server connection" };

    public void Start() => thread.Start();
    public void Abort() { }
}
