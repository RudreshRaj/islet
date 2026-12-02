namespace Islet.Core.Rules;

public readonly record struct PrivacyState(bool MicrophoneInUse, bool CameraInUse)
{
    public bool Any => MicrophoneInUse || CameraInUse;

    // CapabilityAccessManager writes LastUsedTimeStop = 0 while an app holds the device. An app that crashed
    // mid-use leaves that entry behind forever, so the use must also be newer than the process (or boot) that
    // could still be holding it. Times are FILETIME ticks.
    public static bool IsInUse(long lastUsedStart, long lastUsedStop, long holderStartedAt) =>
        lastUsedStart > 0 && lastUsedStop == 0 && lastUsedStart >= holderStartedAt;
}
