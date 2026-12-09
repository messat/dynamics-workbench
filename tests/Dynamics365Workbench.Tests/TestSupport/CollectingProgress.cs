namespace Dynamics365Workbench.Tests.TestSupport;

/// <summary>
/// Records progress reports straight away. Progress&lt;T&gt; posts them asynchronously, which makes tests flaky.
/// </summary>
public sealed class CollectingProgress<T> : IProgress<T>
{
    private readonly List<T> _items = [];

    public IReadOnlyList<T> Items
    {
        get
        {
            lock (_items)
            {
                return _items.ToArray();
            }
        }
    }

    public void Report(T value)
    {
        lock (_items)
        {
            _items.Add(value);
        }
    }
}
