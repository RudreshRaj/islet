namespace Islet.Core.Island;

public enum MediaAction
{
    Previous,
    PlayPause,
    Next,
    Seek,
}

public readonly record struct MediaHit(MediaAction Action, float SeekFraction = 0f);
