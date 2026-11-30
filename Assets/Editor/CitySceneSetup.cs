using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.XR.CoreUtils;

public static class CitySceneSetup
{
    private const string DemoScenePath =
        "Assets/SimplePoly City - Low Poly Assets/Demo/SimplePoly City - Low Poly Assets_Demo Scene.unity";
    private const string CityPrefabRoot = "Assets/SimplePoly City - Low Poly Assets/Prefab/";
    private const string CityRootName = "SimplePoly City (Merged)";
    private const string TeleportScriptGuid = "793fc9edb3d74c45a13d954917c23327";

    [MenuItem("Tools/City/Build City Streets and Ground Teleport")]
    public static void BuildCityAndTeleport()
    {
        Scene targetScene = EditorSceneManager.GetActiveScene();
        if (!targetScene.IsValid() || targetScene.path != "Assets/Scenes/SampleScene.unity")
        {
            Debug.LogError("Open Assets/Scenes/SampleScene.unity before building the merged city.");
            return;
        }

        string scriptPath = AssetDatabase.GUIDToAssetPath(TeleportScriptGuid);
        MonoScript teleportScript = AssetDatabase.LoadAssetAtPath<MonoScript>(scriptPath);
        if (teleportScript == null)
        {
            Debug.LogError("GroundPointTeleport has not finished importing. Wait for compilation and retry.");
            return;
        }

        ConvertCityMaterialsToUrp();

        GameObject oldCityRoot = GameObject.Find(CityRootName);
        if (oldCityRoot != null)
            Undo.DestroyObjectImmediate(oldCityRoot);

        Collider ground = FindWalkableGround();
        if (ground == null)
        {
            Debug.LogError("Could not find the existing walkable ground collider in SampleScene.");
            return;
        }

        int placed = MergeDemoCityIntoScene(targetScene, ground);
        if (placed == 0)
            return;

        XROrigin xrOrigin = Object.FindAnyObjectByType<XROrigin>();
        if (xrOrigin == null)
        {
            Debug.LogError("No XR Origin was found in SampleScene.");
            return;
        }

        GroundPointTeleport teleport = xrOrigin.gameObject.GetComponent<GroundPointTeleport>();
        if (teleport == null)
            teleport = Undo.AddComponent<GroundPointTeleport>(xrOrigin.gameObject);

        SerializedObject serializedTeleport = new SerializedObject(teleport);
        serializedTeleport.FindProperty("originRoot").objectReferenceValue = xrOrigin.transform;
        serializedTeleport.FindProperty("headCamera").objectReferenceValue = xrOrigin.Camera;
        serializedTeleport.FindProperty("walkableGround").objectReferenceValue = ground;
        serializedTeleport.ApplyModifiedPropertiesWithoutUndo();

        MoveRigToCity(xrOrigin, ground);
        EditorSceneManager.MarkSceneDirty(targetScene);
        EditorSceneManager.SaveScene(targetScene);

        Debug.Log("Merged " + placed + " SimplePoly City prefabs into SampleScene and configured point-and-teleport.");
    }

    [MenuItem("Tools/City/Log Building Measurements")]
    public static void LogBuildingMeasurements()
    {
        GameObject reference = GameObject.Find("CalgaryPublicBuilding");
        if (reference != null && GetRendererBounds(reference, out Bounds referenceBounds))
            Debug.Log("Building reference CalgaryPublicBuilding dimensions: " + referenceBounds.size.ToString("F2"));
        else
            Debug.LogWarning("Could not measure CalgaryPublicBuilding in the active scene.");

        Scene scene = EditorSceneManager.GetActiveScene();
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if ((root.name.StartsWith("Facade_") || root.name == "CalgaryMunicipalBuilding" || root.name == "HAS-object") &&
                GetRendererBounds(root, out Bounds bounds))
            {
                Debug.Log(root.name + " dimensions: " + bounds.size.ToString("F2"));
            }
        }

        GameObject cityRoot = GameObject.Find(CityRootName);
        if (cityRoot == null)
            return;

        int buildings = 0;
        float minimumHeight = float.MaxValue;
        float maximumHeight = 0f;
        float totalHeight = 0f;
        foreach (Transform child in cityRoot.transform)
        {
            GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(child.gameObject) as GameObject;
            string path = source == null ? string.Empty : AssetDatabase.GetAssetPath(source);
            if (!path.Contains("/Prefab/Buildings/"))
                continue;
            if (!GetRendererBounds(child.gameObject, out Bounds bounds))
                continue;

            buildings++;
            minimumHeight = Mathf.Min(minimumHeight, bounds.size.y);
            maximumHeight = Mathf.Max(maximumHeight, bounds.size.y);
            totalHeight += bounds.size.y;
        }

        if (buildings > 0)
            Debug.Log("SimplePoly building prefab heights: count=" + buildings +
                      ", min=" + minimumHeight.ToString("F2") +
                      "m, average=" + (totalHeight / buildings).ToString("F2") +
                      "m, max=" + maximumHeight.ToString("F2") + "m.");
    }

    [MenuItem("Tools/City/Scale Surrounding Buildings")]
    public static void ScaleSurroundingBuildings()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.path != "Assets/Scenes/SampleScene.unity")
        {
            Debug.LogError("Open Assets/Scenes/SampleScene.unity before scaling surrounding buildings.");
            return;
        }

        GameObject cityRoot = GameObject.Find(CityRootName);
        if (cityRoot == null)
        {
            Debug.LogError("The merged city was not found in SampleScene.");
            return;
        }

        int cityBuildings = 0;
        foreach (Transform child in cityRoot.transform)
        {
            GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(child.gameObject) as GameObject;
            string path = source == null ? string.Empty : AssetDatabase.GetAssetPath(source);
            if (!path.Contains("/Prefab/Buildings/"))
                continue;

            Undo.RecordObject(child, "Enlarge merged city buildings");
            child.localScale *= 1.5f;
            cityBuildings++;
        }

        int existingBuildings = 0;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Transform item in root.GetComponentsInChildren<Transform>(true))
            {
                if (!item.name.StartsWith("Facade_"))
                    continue;

                Undo.RecordObject(item, "Enlarge surrounding Facade buildings");
                item.localScale *= 1.25f;
                existingBuildings++;
            }
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Scaled " + cityBuildings + " merged city buildings by 1.5x and " +
                  existingBuildings + " existing Facade buildings by 1.25x. Streets, trees, and the central building were left at their current sizes.");
    }

    [MenuItem("Tools/City/Expand City Across Ground Plane")]
    public static void ExpandCityAcrossGroundPlane()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.path != "Assets/Scenes/SampleScene.unity")
        {
            Debug.LogError("Open Assets/Scenes/SampleScene.unity before expanding the city.");
            return;
        }

        GameObject cityRoot = GameObject.Find(CityRootName);
        Collider ground = FindWalkableGround();
        if (cityRoot == null || ground == null || !GetRendererBounds(cityRoot, out Bounds cityBounds))
        {
            Debug.LogError("Could not find the merged city, its renderers, or the walkable ground.");
            return;
        }

        const float edgePadding = 2f;
        Bounds groundBounds = ground.bounds;
        float targetWidth = Mathf.Max(1f, groundBounds.size.x - edgePadding * 2f);
        float targetDepth = Mathf.Max(1f, groundBounds.size.z - edgePadding * 2f);
        float expandX = targetWidth / cityBounds.size.x;
        float expandZ = targetDepth / cityBounds.size.z;

        Undo.RecordObject(cityRoot.transform, "Expand merged city across ground plane");
        Vector3 oldCenter = cityBounds.center;
        Vector3 oldPosition = cityRoot.transform.position;
        Vector3 scale = cityRoot.transform.localScale;
        cityRoot.transform.localScale = new Vector3(scale.x * expandX, scale.y, scale.z * expandZ);

        Vector3 expandedCenter = new Vector3(
            oldPosition.x + (oldCenter.x - oldPosition.x) * expandX,
            oldCenter.y,
            oldPosition.z + (oldCenter.z - oldPosition.z) * expandZ);
        cityRoot.transform.position += new Vector3(
            groundBounds.center.x - expandedCenter.x,
            0f,
            groundBounds.center.z - expandedCenter.z);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Expanded the merged city to " + targetWidth.ToString("F1") + "m by " +
                  targetDepth.ToString("F1") + "m, with " + edgePadding + "m ground-edge padding. " +
                  "Layout multipliers: X=" + expandX.ToString("F2") + ", Z=" + expandZ.ToString("F2") + ".");
    }

    [MenuItem("Tools/City/Remove City Buildings Inside Calgary and HAS")]
    public static void RemoveBuildingsInsideProtectedStructures()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        GameObject cityRoot = GameObject.Find(CityRootName);
        GameObject calgary = GameObject.Find("CalgaryPublicBuilding");
        GameObject has = GameObject.Find("HAS-object");
        if (!scene.IsValid() || scene.path != "Assets/Scenes/SampleScene.unity" || cityRoot == null ||
            calgary == null || has == null || !GetRendererBounds(calgary, out Bounds calgaryBounds) ||
            !GetRendererBounds(has, out Bounds hasBounds))
        {
            Debug.LogError("Could not find the merged city and both protected Calgary/HAS buildings in SampleScene.");
            return;
        }

        List<GameObject> overlaps = new List<GameObject>();
        foreach (Transform child in cityRoot.transform)
        {
            GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(child.gameObject) as GameObject;
            string path = source == null ? string.Empty : AssetDatabase.GetAssetPath(source);
            if (!path.Contains("/Prefab/Buildings/") || !GetRendererBounds(child.gameObject, out Bounds cityBounds))
                continue;

            if (cityBounds.Intersects(calgaryBounds) || cityBounds.Intersects(hasBounds))
                overlaps.Add(child.gameObject);
        }

        foreach (GameObject overlap in overlaps)
            Undo.DestroyObjectImmediate(overlap);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Removed " + overlaps.Count + " merged city buildings intersecting CalgaryPublicBuilding or HAS-object. " +
                  "Both protected buildings and their transforms were left unchanged.");
    }

    private static void ConvertCityMaterialsToUrp()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            Debug.LogError("The URP Lit shader could not be found; city materials were not converted.");
            return;
        }

        string materialFolder = "Assets/SimplePoly City - Low Poly Assets/Materials";
        string[] materialGuids = AssetDatabase.FindAssets("t:Material", new[] { materialFolder });
        int converted = 0;

        foreach (string guid in materialGuids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null || material.shader == urpLit)
                continue;

            Texture texture = material.HasProperty("_BaseMap")
                ? material.GetTexture("_BaseMap")
                : material.GetTexture("_MainTex");
            Color color = material.HasProperty("_BaseColor")
                ? material.GetColor("_BaseColor")
                : material.HasProperty("_Color")
                    ? material.GetColor("_Color")
                    : Color.white;
            Vector2 textureScale = material.HasProperty("_MainTex")
                ? material.GetTextureScale("_MainTex")
                : Vector2.one;
            Vector2 textureOffset = material.HasProperty("_MainTex")
                ? material.GetTextureOffset("_MainTex")
                : Vector2.zero;

            Undo.RecordObject(material, "Convert SimplePoly City material to URP");
            material.shader = urpLit;
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", color);
            material.SetTextureScale("_BaseMap", textureScale);
            material.SetTextureOffset("_BaseMap", textureOffset);
            EditorUtility.SetDirty(material);
            converted++;
        }

        if (converted > 0)
        {
            AssetDatabase.SaveAssets();
            Debug.Log("Converted " + converted + " SimplePoly City materials to URP Lit.");
        }
    }

    private static int MergeDemoCityIntoScene(Scene targetScene, Collider ground)
    {
        if (!File.Exists(DemoScenePath))
        {
            Debug.LogError("The SimplePoly City demo scene is missing: " + DemoScenePath);
            return 0;
        }

        List<Renderer> existingRenderers = GetExistingSceneRenderers(targetScene, ground);
        Scene sourceScene = EditorSceneManager.OpenScene(DemoScenePath, OpenSceneMode.Additive);
        List<GameObject> citySourceRoots = GetCityPrefabRoots(sourceScene);
        Bounds cityBounds = GetCityBounds(citySourceRoots);
        if (citySourceRoots.Count == 0 || cityBounds.size.x <= 0f || cityBounds.size.z <= 0f)
        {
            EditorSceneManager.CloseScene(sourceScene, true);
            Debug.LogError("No imported SimplePoly City prefab layout was found in its demo scene.");
            return 0;
        }

        Bounds groundBounds = ground.bounds;
        const float edgePadding = 1f;
        float fitX = (groundBounds.size.x - edgePadding * 2f) / cityBounds.size.x;
        float fitZ = (groundBounds.size.z - edgePadding * 2f) / cityBounds.size.z;
        float scale = Mathf.Min(1f, fitX, fitZ);

        GameObject cityRoot = new GameObject(CityRootName);
        Undo.RegisterCreatedObjectUndo(cityRoot, "Merge SimplePoly City into SampleScene");
        SceneManager.MoveGameObjectToScene(cityRoot, targetScene);
        cityRoot.transform.position = new Vector3(
            -cityBounds.center.x * scale,
            0f,
            -cityBounds.center.z * scale);
        cityRoot.transform.localScale = Vector3.one * scale;

        int placed = 0;
        int skippedForOverlap = 0;
        foreach (GameObject sourceRoot in citySourceRoots)
        {
            GameObject sourcePrefab = PrefabUtility.GetCorrespondingObjectFromSource(sourceRoot) as GameObject;
            if (sourcePrefab == null)
                continue;

            string prefabPath = AssetDatabase.GetAssetPath(sourcePrefab);
            if (!prefabPath.StartsWith(CityPrefabRoot))
                continue;

            GameObject instance = PrefabUtility.InstantiatePrefab(sourcePrefab, targetScene) as GameObject;
            if (instance == null)
                continue;

            Undo.RegisterCreatedObjectUndo(instance, "Merge SimplePoly City prefab");
            instance.transform.SetParent(cityRoot.transform, false);
            instance.transform.localPosition = sourceRoot.transform.position;
            instance.transform.localRotation = sourceRoot.transform.rotation;
            instance.transform.localScale = sourceRoot.transform.localScale;

            Bounds candidateBounds;
            if (GetRendererBounds(instance, out candidateBounds) &&
                OverlapsExistingBuildings(candidateBounds, existingRenderers))
            {
                Undo.DestroyObjectImmediate(instance);
                skippedForOverlap++;
                continue;
            }

            placed++;
        }

        EditorSceneManager.CloseScene(sourceScene, true);
        EditorSceneManager.SetActiveScene(targetScene);
        Debug.Log("City merge placed " + placed + " prefabs; omitted " + skippedForOverlap +
                  " pieces that intersect existing buildings. Layout scale: " + scale.ToString("0.00") + ".");
        return placed;
    }

    private static List<GameObject> GetCityPrefabRoots(Scene scene)
    {
        List<GameObject> result = new List<GameObject>();
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(root) as GameObject;
            if (source != null && AssetDatabase.GetAssetPath(source).StartsWith(CityPrefabRoot))
                result.Add(root);
        }

        return result;
    }

    private static List<Renderer> GetExistingSceneRenderers(Scene scene, Collider ground)
    {
        List<Renderer> result = new List<Renderer>();
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == CityRootName || root.name == "ground")
                continue;

            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (ground != null && renderer.gameObject == ground.gameObject)
                    continue;
                if (renderer.bounds.size.x > 250f && renderer.bounds.size.z > 150f)
                    continue;
                result.Add(renderer);
            }
        }

        return result;
    }

    private static Bounds GetCityBounds(List<GameObject> roots)
    {
        Bounds result = default;
        bool hasBounds = false;
        foreach (GameObject root in roots)
        {
            if (!GetRendererBounds(root, out Bounds bounds))
                continue;

            if (!hasBounds)
            {
                result = bounds;
                hasBounds = true;
            }
            else
            {
                result.Encapsulate(bounds);
            }
        }

        return result;
    }

    private static bool GetRendererBounds(GameObject root, out Bounds bounds)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
        {
            bounds = default;
            return false;
        }

        bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            bounds.Encapsulate(renderers[i].bounds);
        return true;
    }

    private static bool OverlapsExistingBuildings(Bounds candidate, List<Renderer> existingRenderers)
    {
        for (int i = 0; i < existingRenderers.Count; i++)
        {
            Bounds existing = existingRenderers[i].bounds;
            if (candidate.min.y > existing.max.y + 0.1f || candidate.max.y < existing.min.y - 0.1f)
                continue;

            if (candidate.min.x < existing.max.x && candidate.max.x > existing.min.x &&
                candidate.min.z < existing.max.z && candidate.max.z > existing.min.z)
            {
                return true;
            }
        }

        return false;
    }

    private static Collider FindWalkableGround()
    {
        GameObject groundObject = GameObject.Find("ground");
        if (groundObject == null)
            return null;

        Collider ground = groundObject.GetComponent<Collider>();
        if (ground == null)
            return null;

        ground.isTrigger = false;
        return ground;
    }

    private static void MoveRigToCity(XROrigin origin, Collider ground)
    {
        if (origin.Camera == null)
            return;

        Vector3 cameraPosition = origin.Camera.transform.position;
        Vector3 target = new Vector3(0f, ground.bounds.max.y, -80f);
        Vector3 offset = target - cameraPosition;
        offset.y = 0f;

        CharacterController controller = origin.GetComponent<CharacterController>();
        bool wasEnabled = controller != null && controller.enabled;
        if (wasEnabled)
            controller.enabled = false;
        origin.transform.position += offset;
        if (wasEnabled)
            controller.enabled = true;
    }
}
