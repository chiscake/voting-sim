using System.Collections;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

/// <summary>
/// Play Mode verification on Home: real Player camera ray + Input System "F" (secondary action) toggles the passport,
/// hinge/spine continuity at several open angles, collider coverage, and review screenshots.
/// Batch (xvfb, software GL): -executeMethod PassportPlayModeCheck.Run
/// </summary>
[InitializeOnLoad]
public static class PassportPlayModeCheck
{
    private const string HomeScenePath = "Assets/Scenes/Home.unity";
    private const string ShotDir = "/cursor/stores/self/media/passport";
    private const string LogPath = "/tmp/passport-playchk.txt";

    private static IEnumerator _flow;
    private static readonly System.Collections.Generic.Stack<IEnumerator> FlowStack = new System.Collections.Generic.Stack<IEnumerator>();
    private static double _waitUntil;
    private static readonly StringBuilder Log = new StringBuilder();
    private static bool _ok = true;
    private static PassportOpenable _passport;
    private static PlayerController _player;
    private static Keyboard _keyboard;
    private static Camera _cam;
    private static float _camFov;

    private const string ActiveKey = "PassportPlayModeCheck.Active";

    static PassportPlayModeCheck()
    {
        EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(ActiveKey, false))
            {
                SessionState.SetBool(ActiveKey, false);
                _flow = Flow();
                FlowStack.Clear();
                FlowStack.Push(_flow);
                _waitUntil = 0;
            }
        };
    }

    public static void Run()
    {
        Directory.CreateDirectory(ShotDir);
        EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
        SessionState.SetBool(ActiveKey, true);
        EditorApplication.isPlaying = true;
    }

    private static int _ticks;

    private static void Tick()
    {
        _ticks++;
        if (_flow == null || !EditorApplication.isPlaying || EditorApplication.isCompiling)
            return;
        // Batchmode does not repaint, so the player loop would otherwise only step a few frames per second.
        EditorApplication.QueuePlayerLoopUpdate();
        if (EditorApplication.timeSinceStartup < _waitUntil)
            return;

        bool more = true;
        try
        {
            while (FlowStack.Count > 0)
            {
                IEnumerator top = FlowStack.Peek();
                if (!top.MoveNext())
                {
                    FlowStack.Pop();
                    continue;
                }

                if (top.Current is IEnumerator nested)
                {
                    FlowStack.Push(nested);
                    continue;
                }

                _waitUntil = EditorApplication.timeSinceStartup + (top.Current is float f ? f : 0.0);
                return;
            }

            more = false;
        }
        catch (System.Exception e)
        {
            Out("EXCEPTION " + e);
            _ok = false;
            more = false;
        }

        if (more)
            return;

        _flow = null;
        Out(_ok ? "PLAYCHK PASS" : "PLAYCHK FAIL");
        File.WriteAllText(LogPath, Log.ToString());
        EditorApplication.isPlaying = false;
        EditorApplication.delayCall += () => EditorApplication.Exit(_ok ? 0 : 6);
    }

    private static void Out(string line)
    {
        Log.AppendLine(line);
        Debug.Log("[PLAYCHK] " + line);
    }

    private static void Check(bool condition, string pass, string fail)
    {
        if (condition)
        {
            Out("ok   " + pass);
        }
        else
        {
            _ok = false;
            Out("FAIL " + fail);
        }
    }

    private static IEnumerator Flow()
    {
        yield return 1.0f;
        for (int i = 0; i < 5; i++)
            yield return 0.05f;

        _passport = Object.FindFirstObjectByType<PassportOpenable>();
        _player = Object.FindFirstObjectByType<PlayerController>();
        Check(_passport != null && _player != null, "found passport + player", "missing passport/player");
        if (_passport == null || _player == null)
            yield break;

        Application.runInBackground = true;
        int f0 = Time.frameCount;
        int t0 = _ticks;
        double s0 = EditorApplication.timeSinceStartup;
        float r0 = Time.realtimeSinceStartup;
        yield return 0.3f;
        Out("loop probe: frames=" + (Time.frameCount - f0) + " editorTicks=" + (_ticks - t0) + " editorDt=" + (EditorApplication.timeSinceStartup - s0).ToString("F3") +
            " realtimeDt=" + (Time.realtimeSinceStartup - r0).ToString("F3") + " timeScale=" + Time.timeScale + " unscaledDt=" + Time.unscaledDeltaTime);
        Check(Time.frameCount > f0, "play loop is running", "play loop is not ticking");

        _cam = _player.GetComponentInChildren<Camera>();
        _camFov = _cam.fieldOfView;
        _keyboard = InputSystem.AddDevice<Keyboard>("PassportCheckKeyboard");
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.onAfterUpdate += ApplyPendingKey;
        InputSystem.settings.editorInputBehaviorInPlayMode =
            InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;

        Out("player interactAction enabled=" + _player.interactAction.action.enabled + " pickUpRange=" + _player.pickUpRange);
        foreach (var c in _passport.GetComponentsInChildren<Collider>())
            Out("collider " + Path(c.transform) + " " + c.GetType().Name + " trigger=" + c.isTrigger +
                " layer=" + LayerMask.LayerToName(c.gameObject.layer));

        CheckGeometry();

        // 1. Raycast reach from several player positions while closed.
        Vector3 center = ColliderBounds().center;
        Vector3[] eyes =
        {
            new Vector3(center.x, 1.45f, center.z - 0.55f),
            new Vector3(center.x + 0.1f, 1.6f, center.z - 0.95f),
            new Vector3(center.x + 0.55f, 1.5f, center.z - 0.35f),
            new Vector3(center.x + 0.35f, 1.55f, center.z - 0.35f),
        };
        for (int i = 0; i < eyes.Length; i++)
        {
            Aim(eyes[i], center);
            ExpectRayHitsPassport("closed view " + i);
        }

        // 2. F opens through the real Input System action + PlayerInteractionHandler.
        // Frames are slow under software GL, so the animation is stretched to 2 s to sample it mid-way.
        SetDuration(2f);
        Aim(eyes[1], center);
        yield return 0.3f;
        Check(!_passport.IsOpen, "starts closed", "passport did not start closed");
        PressF();
        yield return 0.7f;
        ReleaseF();
        yield return 0.4f;
        Check(_passport.IsOpen, "F -> IsOpen", "F did not open the passport");
        Out("prompt after open='" + _player.interactionPromptText?.text + "'");
        Check(_passport.Progress > 0.05f && _passport.Progress < 0.95f, "open is animated, not a snap (progress=" + _passport.Progress.ToString("F2") + ")",
            "open snapped (progress=" + _passport.Progress.ToString("F2") + ")");
        yield return 2.0f;
        Check(Mathf.Approximately(_passport.Progress, 1f), "open animation finished", "open animation stuck at " + _passport.Progress);

        CheckSpineContinuity("open");
        Bounds openBounds = ColliderBounds();
        var spineBox = BoxNamed("BodySpine");
        var frontBox = BoxNamed("BodyFront");
        var backBox = BoxNamed("BodyBack");
        Out("open BodyFront world size=" + frontBox.bounds.size.ToString("F4") + " center=" + frontBox.bounds.center.ToString("F3"));
        Out("open BodyBack  world size=" + backBox.bounds.size.ToString("F4") + " center=" + backBox.bounds.center.ToString("F3"));
        Out("open BodySpine world size=" + spineBox.bounds.size.ToString("F4") + " center=" + spineBox.bounds.center.ToString("F3"));
        Check(spineBox.bounds.size.y < 0.002f, "open BodySpine is flat (not a closed-pose wall)", "open BodySpine still tall like closed: " + (spineBox.bounds.size.y*1000f).ToString("F2") + " mm");
        Out("open collider union center=" + openBounds.center.ToString("F3") + " size=" + openBounds.size.ToString("F3"));

        // 3. Open state: both halves + the gutter are clickable and resolve to PassportOpenable.
        Vector3 frontCenter = BoxNamed("BodyFront").bounds.center;
        Vector3 backCenter = BoxNamed("BodyBack").bounds.center;
        Vector3 spineCenter = BoxNamed("BodySpine").bounds.center;
        Out("open-state aim points front=" + frontCenter.ToString("F3") + " back=" + backCenter.ToString("F3") + " spine=" + spineCenter.ToString("F3"));
        foreach (var (label, target) in new[] { ("front half", frontCenter), ("back half", backCenter), ("spine gutter", spineCenter) })
        {
            Aim(new Vector3(target.x, 1.5f, target.z - 0.6f), target);
            ExpectRayHitsPassport("open " + label);
        }

        SetDuration(0.45f);
        yield return Shots("open");

        // 4. F while aiming at the open front half closes it again.
        SetDuration(2f);
        Aim(new Vector3(frontCenter.x, 1.5f, frontCenter.z - 0.6f), frontCenter);
        yield return 0.3f;
        PressF();
        yield return 0.7f;
        ReleaseF();
        yield return 0.4f;
        Check(!_passport.IsOpen, "F on open front half -> closing", "F did not close the passport");
        Check(_passport.Progress > 0.05f && _passport.Progress < 0.95f, "close is animated (progress=" + _passport.Progress.ToString("F2") + ")",
            "close snapped (progress=" + _passport.Progress.ToString("F2") + ")");
        yield return 2.0f;
        Check(Mathf.Approximately(_passport.Progress, 0f), "close animation finished", "close animation stuck at " + _passport.Progress);
        CheckSpineContinuity("closed again");

        // 5. Reversing mid-animation continues from the current pose (no snap).
        Aim(eyes[1], center);
        _passport.SetOpen(true, instant: false);
        yield return 0.9f;
        float mid = _passport.Progress;
        PressF();
        yield return 0.5f;
        ReleaseF();
        float after = _passport.Progress;
        Check(!_passport.IsOpen && mid > 0.1f && mid < 0.95f && after < mid + 0.3f && after > 0.01f,
            "reverse mid-animation continues smoothly (" + mid.ToString("F2") + " -> " + after.ToString("F2") + ")",
            "reverse mid-animation jumped (" + mid.ToString("F2") + " -> " + after.ToString("F2") + ")");
        yield return 2.0f;
        SetDuration(0.45f);
        _passport.SetOpen(false, instant: true);
        yield return 0.4f;

        yield return Shots("closed");

        // 6. Mid-opening pose for the hinge review shot.
        _passport.enabled = false;
        _passport.SetProgress(0.5f);
        CheckSpineContinuity("mid-open frozen");
        yield return ShotsMid();
        _passport.enabled = true;
        _passport.SetOpen(false, instant: true);
        yield return 0.1f;

        _cam.fieldOfView = _camFov;
    }

    private static void SetDuration(float seconds)
    {
        var so = new SerializedObject(_passport);
        so.FindProperty("openCloseDuration").floatValue = seconds;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void CheckGeometry()
    {
        _passport.SetOpen(false, instant: true);
        var back = _passport.CoverBack;
        var front = _passport.Hinge;
        var pageLeft = FindDeep(_passport.transform, "PageLeft");
        var pageRight = FindDeep(_passport.transform, "PageRight");
        float thickLeft = pageLeft.GetComponent<MeshFilter>().sharedMesh.bounds.size.y;
        float thickRight = pageRight.GetComponent<MeshFilter>().sharedMesh.bounds.size.y;
        float coverBackT = back.GetComponent<MeshFilter>().sharedMesh.bounds.size.y;
        float coverFrontT = front.GetComponent<MeshFilter>().sharedMesh.bounds.size.y;
        Out("thickness mm: coverBack=" + (coverBackT * 1000f).ToString("F2") + " coverFront=" + (coverFrontT * 1000f).ToString("F2") +
            " PageLeft=" + (thickLeft * 1000f).ToString("F2") + " PageRight=" + (thickRight * 1000f).ToString("F2"));
        Check(thickLeft > thickRight * 8f, "PageLeft is the thick block, PageRight the thin last sheet",
            "PageLeft/PageRight thickness assignment wrong");
        Check(pageLeft.parent == front, "PageLeft rides CoverFront", "PageLeft is not a child of CoverFront");
        Check(coverBackT < 0.0008f && coverFrontT < 0.0008f, "covers are thin", "covers too thick");

        Bounds closed = default;
        bool first = true;
        foreach (var r in _passport.GetComponentsInChildren<Renderer>())
        {
            if (first) { closed = r.bounds; first = false; }
            else closed.Encapsulate(r.bounds);
        }

        float thicknessMm = Mathf.Min(closed.size.x, Mathf.Min(closed.size.y, closed.size.z)) * 1000f;
        Out("closed overall thickness mm=" + thicknessMm.ToString("F2") + " (spine bulge included)");
        Check(thicknessMm > 4.5f && thicknessMm < 6.5f, "closed thickness realistic", "closed thickness off");

        foreach (var r in _passport.GetComponentsInChildren<Renderer>())
            Out("renderer " + r.name + " world bounds center=" + r.bounds.center.ToString("F4") + " size=" + r.bounds.size.ToString("F4") +
                " enabled=" + r.enabled);

        CheckSpineContinuity("closed");
        foreach (float p in new[] { 0.15f, 0.3f, 0.5f, 0.7f, 0.85f, 1f })
        {
            _passport.SetProgress(p);
            CheckSpineContinuity("progress " + p.ToString("F2"));
        }

        _passport.SetOpen(false, instant: true);
    }

    /// <summary>The spine strip must start on CoverBack's edge and end on CoverFront's edge at every pose.</summary>
    private static void CheckSpineContinuity(string label)
    {
        MeshFilter spine = null;
        foreach (var mf in _passport.GetComponentsInChildren<MeshFilter>(true))
            if (mf.name == "Spine")
                spine = mf;
        if (spine == null || spine.sharedMesh == null)
        {
            Check(false, "", label + ": no spine mesh");
            return;
        }

        Mesh m = spine.sharedMesh;
        var verts = m.vertices;
        float t = _passport.CoverBack.GetComponent<MeshFilter>().sharedMesh.bounds.size.y;
        float h = _passport.CoverBack.GetComponent<MeshFilter>().sharedMesh.bounds.extents.z;

        float worst = 0f;
        foreach (var (tr, s) in new[] { (_passport.CoverBack, "back"), (_passport.Hinge, "front") })
        foreach (float y in new[] { -t * 0.5f, t * 0.5f })
        foreach (float z in new[] { -h, h })
        {
            Vector3 corner = spine.transform.InverseTransformPoint(tr.TransformPoint(new Vector3(0f, y, z)));
            float best = float.MaxValue;
            foreach (var v in verts)
                best = Mathf.Min(best, Vector3.Distance(v, corner));
            worst = Mathf.Max(worst, best);
        }

        Check(worst < 0.00005f, label + ": spine meets both cover edges (max gap " + (worst * 1000f).ToString("F4") + " mm)",
            label + ": spine detached from a cover edge by " + (worst * 1000f).ToString("F3") + " mm");
        CheckSpineShading(label, spine, m);
    }

    /// <summary>
    /// Unity front faces are clockwise, i.e. the front normal of triangle (a,b,c) is cross(b-a, c-a).
    /// Navy faces (outer skin + end caps) must face away from the book interior, paper faces toward it.
    /// </summary>
    private static void CheckSpineShading(string label, MeshFilter spine, Mesh m)
    {
        Check(m.subMeshCount == 2, label + ": spine has navy + paper submeshes", label + ": spine submesh count " + m.subMeshCount);
        int mats = spine.GetComponent<MeshRenderer>().sharedMaterials.Length;
        Check(mats >= 2, label + ": spine renderer has paper+navy materials (" + mats + ")",
            label + ": spine renderer materials " + mats);
        if (m.subMeshCount != 2)
            return;

        Transform pr = FindDeep(_passport.transform, "PageRight");
        Transform pl = FindDeep(_passport.transform, "PageLeft");
        Bounds rb = pr.GetComponent<MeshFilter>().sharedMesh.bounds;
        Bounds lb = pl.GetComponent<MeshFilter>().sharedMesh.bounds;
        Vector3 er = spine.transform.InverseTransformPoint(pr.TransformPoint(new Vector3(rb.max.x, rb.max.y, rb.center.z)));
        Vector3 el = spine.transform.InverseTransformPoint(pl.TransformPoint(new Vector3(lb.max.x, lb.min.y, lb.center.z)));
        Vector3 interior = (er + el) * 0.5f;
        var verts = m.vertices;
        int wrongNavy = 0, wrongPaper = 0, navyTris = 0, paperTris = 0;
        for (int sub = 0; sub < 2; sub++)
        {
            var tris = m.GetTriangles(sub);
            // The last 4 paper triangles are the gutter rectangles; they are checked separately when open
            // (closed they sit inside the cavity and the interior reference is ambiguous for them).
            int limit = sub == 1 ? tris.Length - 12 : tris.Length;
            for (int i = 0; i < limit; i += 3)
            {
                Vector3 a = verts[tris[i]], b = verts[tris[i + 1]], c = verts[tris[i + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-14f)
                    continue;
                float d = Vector3.Dot(n.normalized, interior - (a + b + c) / 3f);
                if (sub == 0) { navyTris++; if (d > 0f) wrongNavy++; }
                else { paperTris++; if (d < 0f) wrongPaper++; }
            }
        }

        Check(wrongNavy == 0 && wrongPaper == 0,
            label + ": spine normals face outward (navy " + navyTris + " tris) / inward (paper " + paperTris + " tris)",
            label + ": spine normals inverted (navy wrong " + wrongNavy + "/" + navyTris + ", paper wrong " + wrongPaper + "/" + paperTris + ")");

        if (_passport.IsOpen && Mathf.Approximately(_passport.Progress, 1f))
        {
            var gutter = m.GetTriangles(1);
            int up = 0, total = 0;
            for (int i = 0; i < gutter.Length; i += 3)
            {
                Vector3 n = Vector3.Cross(verts[gutter[i + 1]] - verts[gutter[i]], verts[gutter[i + 2]] - verts[gutter[i]]).normalized;
                if (Mathf.Abs(n.z) > 0.5f) continue;
                total++;
                if (n.y > 0.3f) up++;
            }

            Check(up >= 4, label + ": open gutter rectangles face up and are page-coloured (" + up + " tris)",
                label + ": open gutter rectangles missing/facing down (" + up + "/" + total + ")");
            Vector3 mid = Vector3.zero;
            Out("open page edges (spine local mm): PageRight=" + (er * 1000f).ToString("F2") + " PageLeft=" + (el * 1000f).ToString("F2"));
        }
    }

    private static void ExpectRayHitsPassport(string label)
    {
        Ray ray = new Ray(_cam.transform.position, _cam.transform.forward);
        int mask = ~(1 << LayerMask.NameToLayer("Player"));
        if (!Physics.Raycast(ray, out RaycastHit hit, _player.pickUpRange, mask))
        {
            Check(false, "", label + ": ray hit nothing");
            return;
        }

        var interactable = hit.collider.GetComponentInParent<ISecondaryInteractable>();
        Check(interactable is PassportOpenable,
            label + ": ray -> " + Path(hit.collider.transform) + " d=" + hit.distance.ToString("F2") + " prompt='" + interactable?.GetSecondaryPrompt() + "'",
            label + ": ray hits " + Path(hit.collider.transform) + " (interactable=" + (interactable != null ? interactable.GetType().Name : "NULL") + ")");
    }

    private static int _pendingKey; // 0 none, 1 press F, 2 release all

    // Written inside the Input System's own update (onAfterUpdate) so pressedInUpdate matches the update step
    // that is current when PlayerInteractionHandler calls WasPressedThisFrame later in the same frame.
    // Queued events never reach the game here (editor not focused in batchmode), so state is written directly.
    private static void ApplyPendingKey()
    {
        if (_pendingKey == 0 || _keyboard == null)
            return;
        InputState.Change(_keyboard, _pendingKey == 1 ? new KeyboardState(Key.F) : new KeyboardState());
        _pendingKey = 0;
    }

    private static void PressF()
    {
        _pendingKey = 1;
    }

    private static void ReleaseF()
    {
        _pendingKey = 2;
    }

    private static void Aim(Vector3 eye, Vector3 target)
    {
        // PlayerLookHandler.LateUpdate rewrites the camera pitch from a private field every frame, so aim by
        // setting the player yaw and that field rather than the camera transform.
        var cc = _player.GetComponent<CharacterController>();
        cc.enabled = false;
        Vector3 flat = target - eye;
        flat.y = 0f;
        _player.transform.rotation = Quaternion.LookRotation(flat.sqrMagnitude > 1e-6f ? flat : Vector3.forward, Vector3.up);
        _player.transform.position += eye - _cam.transform.position;
        float pitch = Mathf.Atan2(eye.y - target.y, flat.magnitude) * Mathf.Rad2Deg;
        var lookField = typeof(PlayerController).GetField("lookHandler", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var look = lookField.GetValue(_player);
        look.GetType().GetField("verticalRotation", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(look, pitch);
        _cam.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        cc.enabled = true;
        Physics.SyncTransforms();
    }

    private static BoxCollider BoxNamed(string name)
    {
        foreach (var c in _passport.GetComponentsInChildren<BoxCollider>())
            if (c.name == name)
                return c;
        return null;
    }

    private static Bounds ColliderBounds()
    {
        Bounds b = default;
        bool first = true;
        foreach (var c in _passport.GetComponentsInChildren<BoxCollider>())
        {
            if (first) { b = c.bounds; first = false; }
            else b.Encapsulate(c.bounds);
        }

        return b;
    }

    private static IEnumerator Shots(string state)
    {
        yield return 0.2f;
        Bounds b = ColliderBounds();
        Transform p = _passport.transform;
        // Viewer side is the passport's local +Z (covers read upright from there).
        Vector3 up = Vector3.up;
        Vector3 side = p.TransformDirection(Vector3.forward);

        _cam.fieldOfView = 24f;
        Aim(b.center + side * 0.30f + up * 0.30f, b.center);
        Shot("passport-" + state + "-on-table.png");

        _cam.fieldOfView = 18f;
        Aim(b.center + side * 0.20f + up * 0.13f + p.TransformDirection(Vector3.right) * (state == "open" ? 0.20f : 0.14f), b.center);
        Shot("passport-" + state + "-edge-thickness.png");

        _cam.fieldOfView = 30f;
        Aim(b.center + up * 0.45f + side * 0.02f, b.center);
        Shot("passport-" + state + "-top.png");

        yield return CollidersProof(state);
        _cam.fieldOfView = _camFov;
    }

    private static IEnumerator ShotsMid()
    {
        yield return 0.2f;
        Bounds b = ColliderBounds();
        Transform p = _passport.transform;
        _cam.fieldOfView = 20f;
        Aim(b.center + p.TransformDirection(Vector3.forward) * 0.18f + Vector3.up * 0.12f + p.TransformDirection(Vector3.right) * 0.12f, b.center);
        Shot("passport-hinge-mid-open.png");
        _cam.fieldOfView = _camFov;
    }

    private static IEnumerator CollidersProof(string state)
    {
        var edges = new GameObject("ColliderProofEdges");
        Shader sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
        var green = new Material(sh);
        green.color = new Color(0.1f, 1f, 0.2f, 1f);
        if (green.HasProperty("_BaseColor"))
            green.SetColor("_BaseColor", green.color);

        int[][] pairs =
        {
            new[] { 0, 1 }, new[] { 2, 3 }, new[] { 4, 5 }, new[] { 6, 7 },
            new[] { 0, 2 }, new[] { 1, 3 }, new[] { 4, 6 }, new[] { 5, 7 },
            new[] { 0, 4 }, new[] { 1, 5 }, new[] { 2, 6 }, new[] { 3, 7 },
        };
        foreach (var box in _passport.GetComponentsInChildren<BoxCollider>())
        {
            var c = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                Vector3 s = new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                c[i] = box.transform.TransformPoint(box.center + Vector3.Scale(box.size * 0.5f, s));
            }

            foreach (var e in pairs)
            {
                Vector3 a = c[e[0]], d = c[e[1]];
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.Destroy(cube.GetComponent<Collider>());
                cube.transform.SetParent(edges.transform, true);
                cube.transform.position = (a + d) * 0.5f;
                cube.transform.rotation = Quaternion.FromToRotation(Vector3.up, (d - a).normalized);
                cube.transform.localScale = new Vector3(0.0007f, (d - a).magnitude, 0.0007f);
                cube.GetComponent<Renderer>().sharedMaterial = green;
            }
        }

        yield return 0.1f;
        Bounds b = ColliderBounds();
        Transform p = _passport.transform;
        _cam.fieldOfView = 22f;
        Aim(b.center + p.TransformDirection(Vector3.forward) * 0.22f + Vector3.up * 0.20f + p.TransformDirection(Vector3.right) * 0.10f, b.center);
        Shot("passport-collider-" + state + ".png");
        Object.Destroy(edges);
        Object.Destroy(green);
        yield return 0.05f;
    }

    private static void Shot(string name)
    {
        const int w = 1600, h = 900;
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        var old = _cam.targetTexture;
        _cam.targetTexture = rt;
        _cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        _cam.targetTexture = old;
        string path = System.IO.Path.Combine(ShotDir, name);
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.Destroy(tex);
        Object.Destroy(rt);
        Out("wrote " + path);
    }

    private static string Path(Transform t)
    {
        var sb = new StringBuilder(t.name);
        while (t.parent != null)
        {
            t = t.parent;
            sb.Insert(0, t.name + "/");
        }

        return sb.ToString();
    }

    private static Transform FindDeep(Transform parent, string name)
    {
        if (parent.name == name)
            return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            var f = FindDeep(parent.GetChild(i), name);
            if (f != null)
                return f;
        }

        return null;
    }
}
