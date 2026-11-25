
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public static class AssignBuildingMaterials
{
    const string Folder = "Assets/Materials/Buildings";

    static Color C(int r, int g, int b) { return new Color(r / 255f, g / 255f, b / 255f, 1f); }

    // Palettes per building prefix, in the order: walls, trim, roof, door, floor
    static Dictionary<string, Color[]> Palettes()
    {
        return new Dictionary<string, Color[]>
        {
            { "CPB", new[] { C(205, 190, 155), C(185, 170, 135), C(120, 110, 100), C(60, 45, 35),  C(150, 150, 150) } },
            { "MC",  new[] { C(60, 100, 165),  C(165, 165, 160), C(120, 120, 125), C(40, 50, 70),  C(150, 150, 150) } },
            { "HAS", new[] { C(150, 85, 65),   C(175, 165, 150), C(110, 60, 50),   C(80, 50, 35),  C(150, 150, 150) } },
        };
    }

    [MenuItem("Tools/Assign Building Materials")]
    static void Assign()
    {
        GameObject[] roots = Selection.gameObjects;
        if (roots.Length == 0)
        {
            Debug.LogWarning("Select the building in the Hierarchy first.");
            return;
        }
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
        {
            Debug.LogError("URP Lit shader not found. Is this a URP project?");
            return;
        }
        EnsureFolder();

        Dictionary<string, Color[]> palettes = Palettes();
        int count = 0;
        foreach (GameObject root in roots)
        {
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                string prefix = PrefixOf(r.transform);
                string kind = KindOf(r.transform);
                Material mat = GetMaterial(shader, palettes, prefix, kind);

                Material[] mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                Undo.RecordObject(r, "Assign building material");
                r.sharedMaterials = mats;
                count++;
            }
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Assigned materials to " + count + " renderers.");
    }

    static string PrefixOf(Transform t)
    {
        for (Transform p = t; p != null; p = p.parent)
        {
            if (p.name.StartsWith("CPB")) return "CPB";
            if (p.name.StartsWith("MC")) return "MC";
            if (p.name.StartsWith("HAS")) return "HAS";
        }
        return "CPB";
    }

    // Looks at the object's name and the names of its parents (Rhino layers become parent objects).
    static string KindOf(Transform t)
    {
        string path = "";
        for (Transform p = t; p != null; p = p.parent) path += p.name.ToLower() + "/";

        if (path.Contains("window")) return "Glass";
        if (path.Contains("door")) return "Door";
        if (path.Contains("roof") || path.Contains("penthouse")) return "Roof";
        if (path.Contains("floor")) return "Floor";
        string[] trim = { "column", "pilaster", "belt", "cornice", "entablature", "steps", "base", "details", "canopy", "chimney" };
        foreach (string s in trim)
            if (path.Contains(s)) return "Trim";
        return "Walls";
    }

    static Material GetMaterial(Shader shader, Dictionary<string, Color[]> palettes, string prefix, string kind)
    {
        string path = Folder + "/" + prefix + "_" + kind + ".mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat != null) return mat;

        Color[] pal = palettes[prefix];
        Color c;
        switch (kind)
        {
            case "Glass": c = prefix == "HAS" ? C(200, 220, 230) : C(125, 170, 215); break;
            case "Trim": c = pal[1]; break;
            case "Roof": c = pal[2]; break;
            case "Door": c = pal[3]; break;
            case "Floor": c = pal[4]; break;
            default: c = pal[0]; break;
        }

        mat = new Material(shader);
        mat.SetColor("_BaseColor", c);
        mat.SetFloat("_Smoothness", kind == "Glass" ? 0.85f : 0.15f);
        mat.SetFloat("_Metallic", kind == "Glass" ? 0.2f : 0f);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    static void EnsureFolder()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Materials"))
            AssetDatabase.CreateFolder("Assets", "Materials");
        if (!AssetDatabase.IsValidFolder(Folder))
            AssetDatabase.CreateFolder("Assets/Materials", "Buildings");
    }
}
