//
//  Outline.cs
//  QuickOutline
//
//  Created by Chris Nolet on 3/30/18.
//  Copyright © 2018 Chris Nolet. All rights reserved.
//

using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[DisallowMultipleComponent]
public class Outline : MonoBehaviour {
  private const int Directions = 16;
  private static HashSet<Mesh> registeredMeshes = new HashSet<Mesh>();

  public enum Mode {
    OutlineAll,
    OutlineVisible,
    OutlineHidden,
    OutlineAndSilhouette,
    SilhouetteOnly
  }

  public Mode OutlineMode {
    get { return outlineMode; }
    set {
      outlineMode = value;
      needsUpdate = true;
    }
  }

  public Color OutlineColor {
    get { return outlineColor; }
    set {
      outlineColor = value;
      needsUpdate = true;
    }
  }

  public float OutlineWidth {
    get { return outlineWidth; }
    set {
      outlineWidth = value;
      needsUpdate = true;
    }
  }

  [SerializeField]
  private Mode outlineMode = Mode.OutlineVisible;

  [SerializeField]
  private Color outlineColor = Color.white;

  [SerializeField, Range(0f, 10f)]
  private float outlineWidth = 2f;

  private Renderer[] renderers;
  private Material outlineMaskMaterial;
  private Material[] outlineFillMaterials;

  private bool needsUpdate;

  private bool depthOccluded;

  /// <summary>
  /// When enabled, both the stencil mask and the outline are depth-tested against scene geometry,
  /// so the outline is hidden behind walls and other objects instead of drawing over them.
  /// </summary>
  public void SetDepthOccluded(bool enabled) {
    if (depthOccluded == enabled)
      return;

    depthOccluded = enabled;
    needsUpdate = true;

    if (outlineMaskMaterial != null && outlineFillMaterials != null)
      UpdateMaterialProperties();
  }

  void Awake() {

    // Cache renderers
    renderers = GetComponentsInChildren<Renderer>();

    // Instantiate outline materials
    outlineMaskMaterial = Instantiate(Resources.Load<Material>(@"Materials/OutlineMask"));
    outlineMaskMaterial.name = "OutlineMask (Instance)";

    var fillSource = Resources.Load<Material>(@"Materials/OutlineFill");
    outlineFillMaterials = new Material[Directions];

    for (var i = 0; i < Directions; i++) {
      var angle = i * Mathf.PI * 2f / Directions;
      outlineFillMaterials[i] = Instantiate(fillSource);
      outlineFillMaterials[i].name = "OutlineFill (Instance)";
      outlineFillMaterials[i].SetVector("_OffsetDir", new Vector4(Mathf.Cos(angle), Mathf.Sin(angle)));
    }

    CombineAllSubmeshes();

    // Apply material properties immediately
    needsUpdate = true;
  }

  void OnEnable() {
    foreach (var renderer in renderers) {

      // Append outline shaders
      var materials = renderer.sharedMaterials.ToList();

      materials.Add(outlineMaskMaterial);
      materials.AddRange(outlineFillMaterials);

      renderer.sharedMaterials = materials.ToArray();
    }
  }

  void OnValidate() {
    needsUpdate = true;
  }

  void Update() {
    if (needsUpdate) {
      needsUpdate = false;

      UpdateMaterialProperties();
    }
  }

  void OnDisable() {
    foreach (var renderer in renderers) {

      // Remove outline shaders
      var materials = renderer.sharedMaterials.ToList();

      materials.Remove(outlineMaskMaterial);
      materials.RemoveAll(m => System.Array.IndexOf(outlineFillMaterials, m) >= 0);

      renderer.sharedMaterials = materials.ToArray();
    }
  }

  void OnDestroy() {

    // Destroy material instances
    Destroy(outlineMaskMaterial);

    foreach (var material in outlineFillMaterials) {
      Destroy(material);
    }
  }

  void CombineAllSubmeshes() {
    foreach (var renderer in renderers) {
      Mesh mesh = null;

      if (renderer is SkinnedMeshRenderer skinned) {
        mesh = skinned.sharedMesh;
      } else if (renderer.TryGetComponent<MeshFilter>(out var meshFilter)) {
        mesh = meshFilter.sharedMesh;
      }

      if (mesh != null && registeredMeshes.Add(mesh)) {
        CombineSubmeshes(mesh, renderer.sharedMaterials);
      }
    }
  }

  void CombineSubmeshes(Mesh mesh, Material[] materials) {

    // Skip meshes with a single submesh
    if (mesh.subMeshCount == 1) {
      return;
    }

    // Skip if submesh count exceeds material count
    if (mesh.subMeshCount > materials.Length) {
      return;
    }

    // Append combined submesh
    mesh.subMeshCount++;
    mesh.SetTriangles(mesh.triangles, mesh.subMeshCount - 1);
  }

  void UpdateMaterialProperties() {
    var always = UnityEngine.Rendering.CompareFunction.Always;
    var lessEqual = UnityEngine.Rendering.CompareFunction.LessEqual;
    var greater = UnityEngine.Rendering.CompareFunction.Greater;

    var maskTest = outlineMode == Mode.OutlineAndSilhouette || outlineMode == Mode.SilhouetteOnly ? lessEqual : always;
    var fillTest = outlineMode == Mode.OutlineVisible ? lessEqual
      : outlineMode == Mode.OutlineHidden || outlineMode == Mode.SilhouetteOnly ? greater
      : always;

    if (depthOccluded) {
      maskTest = lessEqual;
      fillTest = lessEqual;
    }

    var width = outlineMode == Mode.SilhouetteOnly ? 0f : outlineWidth;

    outlineMaskMaterial.SetFloat("_ZTest", (float)maskTest);

    foreach (var material in outlineFillMaterials) {
      material.SetColor("_OutlineColor", outlineColor);
      material.SetFloat("_ZTest", (float)fillTest);
      material.SetFloat("_OutlineWidth", width);

      // A large depth pull can make the outline bleed through thin walls or nearby objects.
      if (depthOccluded && material.HasProperty("_DepthPull"))
        material.SetFloat("_DepthPull", 0.0002f);
    }
  }
}
