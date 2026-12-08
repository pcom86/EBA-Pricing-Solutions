#nullable enable

namespace TenderTool.Web.Navigation;

public sealed class ShellStateNotifier
{
    public event EventHandler? Changed;

    public int QuoteContextVersion { get; private set; }

    public void NotifyChanged() => Changed?.Invoke(this, EventArgs.Empty);

    public void NotifyQuoteContextChanged()
    {
        QuoteContextVersion++;
        NotifyChanged();
    }
}
