using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// One-shot: ensure Phone.fbx remaps exact Blender slots M_ScreenOff / M_BlackPlastic.
/// Source blend lives under Art/Source/Shared/Models/Phone.blend (not under Assets/).
/// </summary>
public static class PolishPhoneScreenMaterials
{
    public static string Run()
    {
        return ReimportPhoneMStarSlots.Run();
    }
}
