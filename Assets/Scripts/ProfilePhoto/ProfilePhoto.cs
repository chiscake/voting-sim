using UnityEngine;

/// <summary>
/// Session-only head-and-shoulders capture. Texture stays readable in memory.
/// Call <see cref="Release"/> when the photo is no longer needed.
/// </summary>
public sealed class ProfilePhoto
{
    public Texture2D Texture { get; }
    public Sprite Sprite { get; }

    public ProfilePhoto(Texture2D texture, Sprite sprite)
    {
        Texture = texture;
        Sprite = sprite;
    }

    public bool IsValid => Texture != null && Sprite != null;

    public void Release()
    {
        if (Sprite != null)
            Object.Destroy(Sprite);
        if (Texture != null)
            Object.Destroy(Texture);
    }
}
