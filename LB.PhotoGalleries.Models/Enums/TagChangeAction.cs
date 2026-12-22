namespace LB.PhotoGalleries.Models.Enums;

public enum TagChangeAction
{
    /// <summary>
    /// Give a tag's photos another tag instead. If that tag is already in use, the two are merged.
    /// </summary>
    Rename,

    /// <summary>
    /// Take a tag off its photos.
    /// </summary>
    Delete
}
