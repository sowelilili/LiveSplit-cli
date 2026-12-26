using System;
using System.Threading;

namespace LiveSplit.Tests.Localization;

/// <summary>Windows Forms insists on single threaded apartments, which only exist on Windows.</summary>
internal sealed class Thread(ThreadStart start)
{
    private readonly System.Threading.Thread thread = new(start);
    public void SetApartmentState(ApartmentState state) { }
    public void Start() => thread.Start();
    public void Join() => thread.Join();
}
