using UnityEditor;
using UnityEngine;

public static class FixPhoneViewPose
{
    public static string Main()
    {
        const string playerPath = "Assets/Prefabs/Player.prefab";
        var playerRoot = PrefabUtility.LoadPrefabContents(playerPath);
        try
        {
            var camera = playerRoot.GetComponentInChildren<Camera>(true);
            if (camera == null || camera.name != "Main Camera")
            {
                // Prefer the gameplay camera named Main Camera
                foreach (var cam in playerRoot.GetComponentsInChildren<Camera>(true))
                {
                    if (cam.name == "Main Camera")
                    {
                        camera = cam;
                        break;
                    }
                }
            }

            if (camera == null)
                return "ERROR: Main Camera missing";

            var phoneView = camera.transform.Find("PhoneView");
            if (phoneView == null)
            {
                foreach (Transform t in playerRoot.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "PhoneView")
                    {
                        phoneView = t;
                        break;
                    }
                }
            }

            if (phoneView == null)
                return "ERROR: PhoneView missing";

            // Not under Camera — Scene view skips renderers parented to the game camera.
            // Authored mesh is real-world scale; PlayerPhoneFovHandler zooms FOV toward the screen.
            phoneView.SetParent(playerRoot.transform, true);

            var anchor = phoneView.GetComponent<PhoneViewCameraAnchor>();
            if (anchor == null)
                anchor = phoneView.gameObject.AddComponent<PhoneViewCameraAnchor>();
            // Screen +Y → camera; Y180 keeps volume rocker on the viewer's right.
            anchor.Configure(
                camera.transform,
                new Vector3(0f, 0f, 0.45f),
                new Vector3(90f, 180f, 0f),
                1f);
            phoneView.gameObject.SetActive(false);

            // Keep PlayerController.phoneView reference
            var pc = playerRoot.GetComponent<PlayerController>();
            var so = new SerializedObject(pc);
            so.FindProperty("phoneView").objectReferenceValue = phoneView.gameObject;
            so.ApplyModifiedPropertiesWithoutUndo();

            var ui = playerRoot.GetComponent<PhoneUIController>();
            if (ui != null)
            {
                var soUi = new SerializedObject(ui);
                soUi.FindProperty("phoneView").objectReferenceValue = phoneView.gameObject;
                soUi.ApplyModifiedPropertiesWithoutUndo();
            }

            PrefabUtility.SaveAsPrefabAsset(playerRoot, playerPath);
            return "OK: PhoneView anchored to player, facing camera, pos=(0,0,0.45) rot=(90,180,0) scale=1";
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(playerRoot);
        }
    }
}
