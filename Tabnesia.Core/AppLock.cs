namespace Tabnesia;

/// <summary>
/// Whether the app is locked, and when to ask for a fingerprint: once each time the app comes
/// back, never twice at the same time. The cover and the prompt itself are MainActivity.Lock.cs.
/// </summary>
sealed class AppLock
{
    bool promptOnResume; // ask once each time the app is locked, not again after a cancel

    public bool Locked { get; private set; }

    /// <summary>The fingerprint prompt or the PIN screen is up.</summary>
    public bool Authenticating { get; private set; }

    /// <summary>
    /// Locks, if the setting is on, there are tabs to hide, the phone has a screen lock to check
    /// against, and this isn't a scripted test run. False if it didn't.
    /// </summary>
    public bool TryLock(bool enabled, bool hasTabsToHide, bool deviceSecure, bool testSession)
    {
        if (!enabled || !hasTabsToHide || !deviceSecure || testSession)
            return false;
        Locked = true;
        // Each time the app comes back, ask once more, unless the app was only hidden by
        // the PIN screen it opened itself (asking again after a cancel there would loop).
        if (!Authenticating)
            promptOnResume = true;
        return true;
    }

    /// <summary>The app is back in front: true if it should ask now (then not again until it locks again).</summary>
    public bool TakePrompt()
    {
        if (!Locked || !promptOnResume || Authenticating)
            return false;
        promptOnResume = false;
        return true;
    }

    public void PromptStarted() => Authenticating = true;

    /// <summary>Cancelled or failed: still locked.</summary>
    public void PromptEnded() => Authenticating = false;

    public void Unlock() => Locked = Authenticating = false;
}
