namespace VRCDollyManager.Models;

public enum DollyChangeType
{
    Added,
    Updated,
    /// <summary>The file is gone from disk. It may come back, such as when another program rewrites it.</summary>
    Removed,
    /// <summary>The user deleted the dolly in the app.</summary>
    Deleted
}