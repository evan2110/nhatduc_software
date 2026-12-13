namespace NhatDucSoftware.Web.Services;

/// <summary>
/// Links the notification bell (its own interactive component in the layout) with the notifications page in the same circuit:
/// the page reports reads and changes so the bell counts again, and the bell asks an open page to show a post.
/// </summary>
public class AnnouncementBellState
{
    private Action<int>? _openOnPage;

    public event Action? Changed;

    public void NotifyChanged() => Changed?.Invoke();

    /// <summary>The notifications page registers while it is shown; the returned object unregisters it.</summary>
    public IDisposable RegisterPage(Action<int> open)
    {
        _openOnPage = open;
        return new Registration(this, open);
    }

    /// <summary>Shows the post on the notifications page if it is open; false when the caller has to navigate there.</summary>
    public bool TryOpenOnPage(int announcementId)
    {
        var open = _openOnPage;
        if (open is null)
        {
            return false;
        }

        open(announcementId);
        return true;
    }

    private sealed class Registration(AnnouncementBellState owner, Action<int> open) : IDisposable
    {
        public void Dispose()
        {
            if (owner._openOnPage == open)
            {
                owner._openOnPage = null;
            }
        }
    }
}
