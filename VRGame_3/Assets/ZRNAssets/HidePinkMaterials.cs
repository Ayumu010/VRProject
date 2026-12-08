
using UnityEngine;
using UnityEditor;
using System.Collections.Generic;

public static class HidePinkMaterials
{
    private static readonly HashSet<string> TargetShaders = new()
    {
        "su_VertexCol_1UV_Single",
        "StandardDoubleClip",
        "su_Double_Clip",
        "StandardDonbleClip"
    };

    [MenuItem("Tools/Materials/Hide Broken Shader Objects")]
    private static void HideBrokenObjects()
    {
        int hiddenCount = 0;

        Renderer[] renderers =
            Object.FindObjectsByType<Renderer>(
                FindObjectsSortMode.None);

        foreach (Renderer renderer in renderers)
        {
            if (renderer == null || !renderer.gameObject.activeSelf)
                continue;

            foreach (Material material in renderer.sharedMaterials)
            {
                if (material == null || material.shader == null)
                    continue;

                if (!TargetShaders.Contains(material.shader.name))
                    continue;

                Undo.RecordObject(
                    renderer.gameObject,
                    "Hide Broken Shader Object");

                renderer.gameObject.SetActive(false);
                hiddenCount++;

                Debug.Log(
                    $"Hidden: {renderer.gameObject.name} / {material.shader.name}");

                break;
            }
        }

        Debug.Log(
            $"Broken shader objects hidden: {hiddenCount}");
    }
}
