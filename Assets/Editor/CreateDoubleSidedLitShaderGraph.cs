using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Builds <c>SG_DoubleSidedLit</c>: URP Lit Shader Graph with Render Face = Both
/// and world normals flipped for back faces (Is Front Face → Branch).
/// </summary>
public static class CreateDoubleSidedLitShaderGraph
{
    const string GraphPath = "Assets/Art/Shared/Shaders/SG_DoubleSidedLit.shadergraph";
    const string MenuPath = "Voting Sim/Art/Create Double-Sided Lit Shader Graph";

    [MenuItem(MenuPath)]
    public static void Create()
    {
        string result = Build(GraphPath);
        Debug.Log(result);
    }

    /// <summary>Callable from MCP / batch. Returns a short status string.</summary>
    public static string Build(string path = GraphPath)
    {
        var sgAsm = UnityEngine.Assemblies.CurrentAssemblies.GetLoadedAssemblies()
            .First(a => a.GetName().Name == "Unity.ShaderGraph.Editor");
        var urpAsm = UnityEngine.Assemblies.CurrentAssemblies.GetLoadedAssemblies()
            .First(a => a.GetName().Name == "Unity.RenderPipelines.Universal.Editor");

        Type graphDataType = sgAsm.GetType("UnityEditor.ShaderGraph.GraphData", true);
        Type fileUtilitiesType = sgAsm.GetType("UnityEditor.ShaderGraph.FileUtilities", true);
        Type blockFieldsType = sgAsm.GetType("UnityEditor.ShaderGraph.BlockFields", true);
        Type surfaceDescType = blockFieldsType.GetNestedType("SurfaceDescription");
        Type vertexDescType = blockFieldsType.GetNestedType("VertexDescription");
        Type blockFieldDescType = sgAsm.GetType("UnityEditor.ShaderGraph.BlockFieldDescriptor", true);
        Type targetType = sgAsm.GetType("UnityEditor.ShaderGraph.Target", true);
        Type universalTargetType = urpAsm.GetType("UnityEditor.Rendering.Universal.ShaderGraph.UniversalTarget", true);
        Type universalLitSubTargetType = urpAsm.GetType("UnityEditor.Rendering.Universal.ShaderGraph.UniversalLitSubTarget", true);
        Type renderFaceType = urpAsm.GetType("UnityEditor.Rendering.Universal.ShaderGraph.RenderFace", true);
        Type categoryDataType = sgAsm.GetType("UnityEditor.ShaderGraph.CategoryData", true);
        Type isFrontFaceType = sgAsm.GetType("UnityEditor.ShaderGraph.IsFrontFaceNode", true);
        Type normalVectorType = sgAsm.GetType("UnityEditor.ShaderGraph.NormalVectorNode", true);
        Type negateType = sgAsm.GetType("UnityEditor.ShaderGraph.NegateNode", true);
        Type branchType = sgAsm.GetType("UnityEditor.ShaderGraph.BranchNode", true);
        Type sampleTexType = sgAsm.GetType("UnityEditor.ShaderGraph.SampleTexture2DNode", true);
        Type propertyNodeType = sgAsm.GetType("UnityEditor.ShaderGraph.PropertyNode", true);
        Type blockNodeType = sgAsm.GetType("UnityEditor.ShaderGraph.BlockNode", true);
        Type abstractNodeType = sgAsm.GetType("UnityEditor.ShaderGraph.AbstractMaterialNode", true);
        Type texturePropType = sgAsm.GetType("UnityEditor.ShaderGraph.Internal.Texture2DShaderProperty", true);
        Type colorPropType = sgAsm.GetType("UnityEditor.ShaderGraph.Internal.ColorShaderProperty", true);
        Type vector1PropType = sgAsm.GetType("UnityEditor.ShaderGraph.Internal.Vector1ShaderProperty", true);
        Type coordinateSpaceType = sgAsm.GetType("UnityEditor.ShaderGraph.Internal.CoordinateSpace", true);
        Type drawStateType = sgAsm.GetType("UnityEditor.Graphing.DrawState", true);

        object GetStatic(Type t, string name) =>
            t.GetField(name, BindingFlags.Public | BindingFlags.Static).GetValue(null);

        object New(Type t) => Activator.CreateInstance(t, nonPublic: true);

        object graph = New(graphDataType);
        graphDataType.GetMethod("AddContexts").Invoke(graph, null);

        object target = New(universalTargetType);
        universalTargetType.GetMethod("TrySetActiveSubTarget")
            .Invoke(target, new object[] { universalLitSubTargetType });
        object both = Enum.Parse(renderFaceType, "Both");
        universalTargetType.GetProperty("renderFace").SetValue(target, both);
        // Keep receive shadows so reverse folds get proper contact shading.
        universalTargetType.GetProperty("receiveShadows").SetValue(target, true);

        object[] blockObjs =
        {
            GetStatic(vertexDescType, "Position"),
            GetStatic(vertexDescType, "Normal"),
            GetStatic(vertexDescType, "Tangent"),
            GetStatic(surfaceDescType, "BaseColor"),
            GetStatic(surfaceDescType, "NormalWS"),
            GetStatic(surfaceDescType, "Metallic"),
            GetStatic(surfaceDescType, "Smoothness"),
            GetStatic(surfaceDescType, "Emission"),
            GetStatic(surfaceDescType, "Occlusion"),
        };
        Array blockArr = Array.CreateInstance(blockFieldDescType, blockObjs.Length);
        for (int i = 0; i < blockObjs.Length; i++)
            blockArr.SetValue(blockObjs[i], i);

        Array targetArr = Array.CreateInstance(targetType, 1);
        targetArr.SetValue(target, 0);

        graphDataType.GetMethod("InitializeOutputs")
            .Invoke(graph, new object[] { targetArr, blockArr });

        Type shaderInputType = sgAsm.GetType("UnityEditor.ShaderGraph.Internal.ShaderInput", true);
        Type listType = typeof(System.Collections.Generic.List<>).MakeGenericType(shaderInputType);
        object emptyChildren = Activator.CreateInstance(listType);
        object defaultCategory = categoryDataType
            .GetMethod("DefaultCategory", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Invoke(null, new[] { emptyChildren });
        graphDataType.GetMethod("AddCategory").Invoke(graph, new object[] { defaultCategory });
        graphDataType.GetProperty("path").SetValue(graph, "Shader Graphs");

        // Properties matching URP Lit / M_Flag
        object baseMapProp = New(texturePropType);
        SetShaderInput(baseMapProp, "Base Map", "_BaseMap");
        AddGraphInput(graph, graphDataType, sgAsm, baseMapProp);

        object baseColorProp = New(colorPropType);
        SetShaderInput(baseColorProp, "Base Color", "_BaseColor");
        TrySetColorValue(baseColorProp, colorPropType, Color.white);
        AddGraphInput(graph, graphDataType, sgAsm, baseColorProp);

        object metallicProp = New(vector1PropType);
        SetShaderInput(metallicProp, "Metallic", "_Metallic");
        vector1PropType.GetProperty("value").SetValue(metallicProp, 0f);
        AddGraphInput(graph, graphDataType, sgAsm, metallicProp);

        object smoothnessProp = New(vector1PropType);
        SetShaderInput(smoothnessProp, "Smoothness", "_Smoothness");
        // Fabric: keep env reflections low so reverse side does not wash to grey.
        vector1PropType.GetProperty("value").SetValue(smoothnessProp, 0.05f);
        AddGraphInput(graph, graphDataType, sgAsm, smoothnessProp);

        object backfaceFillProp = New(vector1PropType);
        SetShaderInput(backfaceFillProp, "Backface Fill", "_BackfaceFill");
        // Default 0: emission fill flattens reverse-side lighting/shadows. Raise only if needed.
        vector1PropType.GetProperty("value").SetValue(backfaceFillProp, 0f);
        AddGraphInput(graph, graphDataType, sgAsm, backfaceFillProp);

        // Nodes
        object isFront = New(isFrontFaceType);
        object normalWS = New(normalVectorType);
        // GeometryNode.space is get-only; set private m_Space = World
        object worldSpace = Enum.Parse(coordinateSpaceType, "World");
        FieldInfo spaceField = normalVectorType.GetField("m_Space", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? normalVectorType.BaseType.GetField("m_Space", BindingFlags.Instance | BindingFlags.NonPublic);
        spaceField.SetValue(normalWS, worldSpace);

        object negate = New(negateType);
        object branchNormal = New(branchType);
        object branchEmission = New(branchType);
        object sample = New(sampleTexType);
        object propBaseMap = New(propertyNodeType);
        object propBaseColor = New(propertyNodeType);
        object propMetallic = New(propertyNodeType);
        object propSmoothness = New(propertyNodeType);
        object propBackfaceFill = New(propertyNodeType);
        Type vector3NodeType = sgAsm.GetType("UnityEditor.ShaderGraph.Vector3Node", true);
        object zeroVec = New(vector3NodeType);
        // Vector3Node value → black/zero for front-face emission
        TrySetVector3Value(zeroVec, Vector3.zero);

        MethodInfo addNode = graphDataType.GetMethod("AddNode");
        object[] nodes =
        {
            isFront, normalWS, negate, branchNormal, branchEmission, sample, zeroVec,
            propBaseMap, propBaseColor, propMetallic, propSmoothness, propBackfaceFill
        };
        foreach (object n in nodes)
            addNode.Invoke(graph, new object[] { n, true });

        // Wire PropertyNode.property
        propertyNodeType.GetProperty("property").SetValue(propBaseMap, baseMapProp);
        propertyNodeType.GetProperty("property").SetValue(propBaseColor, baseColorProp);
        propertyNodeType.GetProperty("property").SetValue(propMetallic, metallicProp);
        propertyNodeType.GetProperty("property").SetValue(propSmoothness, smoothnessProp);
        propertyNodeType.GetProperty("property").SetValue(propBackfaceFill, backfaceFillProp);

        SetNodePos(abstractNodeType, drawStateType, isFront, new Vector2(-600, 200));
        SetNodePos(abstractNodeType, drawStateType, normalWS, new Vector2(-600, 320));
        SetNodePos(abstractNodeType, drawStateType, negate, new Vector2(-400, 400));
        SetNodePos(abstractNodeType, drawStateType, branchNormal, new Vector2(-200, 280));
        SetNodePos(abstractNodeType, drawStateType, propBaseMap, new Vector2(-700, -40));
        SetNodePos(abstractNodeType, drawStateType, sample, new Vector2(-450, -40));
        SetNodePos(abstractNodeType, drawStateType, propBaseColor, new Vector2(-450, 80));
        SetNodePos(abstractNodeType, drawStateType, propMetallic, new Vector2(-200, 120));
        SetNodePos(abstractNodeType, drawStateType, propSmoothness, new Vector2(-200, 180));
        SetNodePos(abstractNodeType, drawStateType, propBackfaceFill, new Vector2(-450, 480));
        SetNodePos(abstractNodeType, drawStateType, zeroVec, new Vector2(-200, 360));
        SetNodePos(abstractNodeType, drawStateType, branchEmission, new Vector2(0, 420));

        MethodInfo getSlotRef = abstractNodeType.GetMethod("GetSlotReference", new[] { typeof(int) });
        MethodInfo connect = graphDataType.GetMethod("Connect");

        void Connect(object fromNode, int fromSlot, object toNode, int toSlot)
        {
            object fromRef = getSlotRef.Invoke(fromNode, new object[] { fromSlot });
            object toRef = getSlotRef.Invoke(toNode, new object[] { toSlot });
            connect.Invoke(graph, new[] { fromRef, toRef });
        }

        // NormalWS → Negate
        Connect(normalWS, 0, negate, 0);
        // IsFrontFace → Branch.Predicate (0)
        Connect(isFront, 0, branchNormal, 0);
        // NormalWS → Branch.True (1)
        Connect(normalWS, 0, branchNormal, 1);
        // Negate → Branch.False (2)
        Connect(negate, 1, branchNormal, 2);

        // Find NormalWS / BaseColor / Metallic / Smoothness / Emission block nodes
        object normalBlock = FindBlock(graph, graphDataType, blockNodeType, "NormalWS");
        object baseColorBlock = FindBlock(graph, graphDataType, blockNodeType, "BaseColor");
        object metallicBlock = FindBlock(graph, graphDataType, blockNodeType, "Metallic");
        object smoothnessBlock = FindBlock(graph, graphDataType, blockNodeType, "Smoothness");
        object emissionBlock = FindBlock(graph, graphDataType, blockNodeType, "Emission");

        // Branch.Out (3) → NormalWS block
        Connect(branchNormal, 3, normalBlock, 0);

        // BaseMap prop → Sample Texture (slot 1)
        Connect(propBaseMap, 0, sample, 1);
        Type multiplyType = sgAsm.GetType("UnityEditor.ShaderGraph.MultiplyNode", true);
        object multiplyAlbedo = New(multiplyType);
        object multiplyFill = New(multiplyType);
        addNode.Invoke(graph, new object[] { multiplyAlbedo, true });
        addNode.Invoke(graph, new object[] { multiplyFill, true });
        SetNodePos(abstractNodeType, drawStateType, multiplyAlbedo, new Vector2(-200, -20));
        SetNodePos(abstractNodeType, drawStateType, multiplyFill, new Vector2(-200, 480));
        Connect(sample, 0, multiplyAlbedo, 0);
        Connect(propBaseColor, 0, multiplyAlbedo, 1);
        Connect(multiplyAlbedo, 2, baseColorBlock, 0);

        // Backface fill: Emission = IsFrontFace ? 0 : albedo * _BackfaceFill
        // Keeps reverse-side colors readable when lighting/ambient alone washes them out.
        Connect(multiplyAlbedo, 2, multiplyFill, 0);
        Connect(propBackfaceFill, 0, multiplyFill, 1);
        Connect(isFront, 0, branchEmission, 0);
        Connect(zeroVec, 0, branchEmission, 1); // front → no emission
        Connect(multiplyFill, 2, branchEmission, 2); // back → albedo fill
        Connect(branchEmission, 3, emissionBlock, 0);

        Connect(propMetallic, 0, metallicBlock, 0);
        Connect(propSmoothness, 0, smoothnessBlock, 0);

        graphDataType.GetMethod("ValidateGraph").Invoke(graph, null);

        string dir = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        if (!AssetDatabase.IsValidFolder(dir))
        {
            // Assets/Art/Shared/Shaders
            if (!AssetDatabase.IsValidFolder("Assets/Art/Shared/Shaders"))
                AssetDatabase.CreateFolder("Assets/Art/Shared", "Shaders");
        }

        fileUtilitiesType.GetMethod("WriteShaderGraphToDisk", BindingFlags.Public | BindingFlags.Static)
            .Invoke(null, new[] { path, graph });
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

        Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
        if (shader == null)
            return "Wrote graph but shader failed to import: " + path;

        // Rebind M_Flag
        Material flag = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Shared/Materials/M_Flag.mat");
        if (flag != null)
        {
            Texture baseMap = flag.GetTexture("_BaseMap");
            Color baseColor = flag.HasProperty("_BaseColor") ? flag.GetColor("_BaseColor") : Color.white;
            float metallic = flag.HasProperty("_Metallic") ? flag.GetFloat("_Metallic") : 0f;

            flag.shader = shader;
            if (baseMap != null)
                flag.SetTexture("_BaseMap", baseMap);
            flag.SetColor("_BaseColor", baseColor);
            flag.SetFloat("_Metallic", metallic);
            flag.SetFloat("_Smoothness", 0.05f);
            if (flag.HasProperty("_BackfaceFill"))
                flag.SetFloat("_BackfaceFill", 0f);
            EditorUtility.SetDirty(flag);
            AssetDatabase.SaveAssets();
        }

        // Ensure scene Cloth can receive shadows again
        foreach (Transform tr in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
        {
            if (tr.name != "Cloth" || tr.parent == null || tr.parent.name != "Flagpole")
                continue;
            var mr = tr.GetComponent<MeshRenderer>();
            if (mr == null)
                continue;
            mr.receiveShadows = true;
            EditorUtility.SetDirty(mr);
        }

        return "Created " + path + " shader=" + shader.name + " M_Flag rebound=" + (flag != null);
    }

    static void AddGraphInput(object graph, Type graphDataType, Assembly sgAsm, object prop)
    {
        Type shaderInputType = sgAsm.GetType("UnityEditor.ShaderGraph.Internal.ShaderInput", true);
        graphDataType.GetMethod("AddGraphInput", new[] { shaderInputType, typeof(int) })
            .Invoke(graph, new object[] { prop, -1 });
    }

    static void SetShaderInput(object prop, string displayName, string referenceName)
    {
        Type t = prop.GetType();
        while (t != null)
        {
            PropertyInfo display = t.GetProperty("displayName", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (display != null && display.CanWrite)
            {
                display.SetValue(prop, displayName);
                break;
            }

            t = t.BaseType;
        }

        t = prop.GetType();
        while (t != null)
        {
            PropertyInfo ov = t.GetProperty("overrideReferenceName", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (ov != null && ov.CanWrite)
            {
                ov.SetValue(prop, referenceName);
                break;
            }

            FieldInfo f = t.GetField("m_OverrideReferenceName", BindingFlags.Instance | BindingFlags.NonPublic);
            if (f != null)
            {
                f.SetValue(prop, referenceName);
                break;
            }

            t = t.BaseType;
        }
    }

    static void TrySetColorValue(object prop, Type colorPropType, Color color)
    {
        PropertyInfo valueProp = colorPropType.GetProperty("value");
        if (valueProp == null)
            return;
        object current = valueProp.GetValue(prop);
        if (current is Color)
        {
            valueProp.SetValue(prop, color);
            return;
        }

        // Some versions wrap color
        if (current != null)
        {
            PropertyInfo colorField = current.GetType().GetProperty("color")
                ?? current.GetType().GetProperty("value");
            if (colorField != null && colorField.PropertyType == typeof(Color))
            {
                colorField.SetValue(current, color);
                valueProp.SetValue(prop, current);
            }
        }
    }

    static void TrySetVector3Value(object vector3Node, Vector3 value)
    {
        Type t = vector3Node.GetType();
        PropertyInfo valueProp = t.GetProperty("value", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (valueProp != null && valueProp.CanWrite && valueProp.PropertyType == typeof(Vector3))
        {
            valueProp.SetValue(vector3Node, value);
            return;
        }

        // Vector3Node often exposes x/y/z slots via Vector3ShaderProperty-like fields
        FieldInfo f = t.GetField("m_Value", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? t.GetField("m_Value", BindingFlags.Instance | BindingFlags.Public);
        if (f != null)
        {
            if (f.FieldType == typeof(Vector3))
                f.SetValue(vector3Node, value);
            else if (f.FieldType == typeof(Vector4))
                f.SetValue(vector3Node, new Vector4(value.x, value.y, value.z, 0f));
        }
    }

    static void SetNodePos(Type abstractNodeType, Type drawStateType, object node, Vector2 pos)
    {
        PropertyInfo posProp = abstractNodeType.GetProperty("position");
        if (posProp != null && posProp.CanWrite)
        {
            // position may be Rect
            if (posProp.PropertyType == typeof(Rect))
                posProp.SetValue(node, new Rect(pos.x, pos.y, 0, 0));
            else
                posProp.SetValue(node, pos);
            return;
        }

        PropertyInfo drawStateProp = abstractNodeType.GetProperty("drawState");
        object ds = drawStateProp.GetValue(node);
        FieldInfo posField = drawStateType.GetField("m_Position", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? drawStateType.GetField("position", BindingFlags.Instance | BindingFlags.Public);
        if (posField != null)
        {
            if (posField.FieldType == typeof(Rect))
                posField.SetValue(ds, new Rect(pos.x, pos.y, 0, 0));
            drawStateProp.SetValue(node, ds);
        }
    }

    static object FindBlock(object graph, Type graphDataType, Type blockNodeType, string name)
    {
        MethodInfo getNodes = graphDataType.GetMethods()
            .First(m => m.Name == "GetNodes" && m.IsGenericMethodDefinition);
        MethodInfo getBlocks = getNodes.MakeGenericMethod(blockNodeType);
        var blocks = getBlocks.Invoke(graph, null) as System.Collections.IEnumerable;
        foreach (object block in blocks)
        {
            object descriptor = blockNodeType.GetProperty("descriptor").GetValue(block);
            if (descriptor == null)
                continue;
            string descName = (string)descriptor.GetType().GetProperty("name").GetValue(descriptor);
            if (descName == name)
                return block;
        }

        throw new InvalidOperationException("Block not found: " + name);
    }
}
