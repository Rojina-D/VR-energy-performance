using System.Collections.Generic;
using System.IO;
using System.Globalization;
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

    [MenuItem("Tools/City/Convert Scene Materials to URP")]
    public static void ConvertSceneMaterialsToUrp()
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            Debug.LogError("URP Lit shader could not be found.");
            return;
        }

        const string folder = "Assets/Materials/URP Converted";
        if (!AssetDatabase.IsValidFolder("Assets/Materials"))
            AssetDatabase.CreateFolder("Assets", "Materials");
        if (!AssetDatabase.IsValidFolder(folder))
            AssetDatabase.CreateFolder("Assets/Materials", "URP Converted");

        Dictionary<Material, Material> replacements = new Dictionary<Material, Material>();
        Dictionary<string, Material> missingFacadeMaterials = new Dictionary<string, Material>();
        int converted = 0;
        foreach (Renderer renderer in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            Material[] slots = renderer.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < slots.Length; i++)
            {
                Material original = slots[i];
                if (original == null)
                {
                    Transform facadeRoot = renderer.transform;
                    while (facadeRoot != null && !facadeRoot.name.StartsWith("Facade_"))
                        facadeRoot = facadeRoot.parent;
                    if (facadeRoot == null)
                        continue;

                    string key = facadeRoot.name;
                    if (!missingFacadeMaterials.TryGetValue(key, out Material fallback))
                    {
                        Color color = key.Contains("Brick") ? new Color(0.55f, 0.30f, 0.22f) :
                            key.Contains("Limestone") ? new Color(0.68f, 0.63f, 0.52f) :
                            key.Contains("Glass") ? new Color(0.27f, 0.48f, 0.58f) :
                            key.Contains("Concrete") ? new Color(0.48f, 0.49f, 0.47f) :
                            key.Contains("Shop") ? new Color(0.68f, 0.54f, 0.38f) :
                            new Color(0.60f, 0.56f, 0.49f);
                        string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + key + "_Fallback_URP.mat");
                        fallback = new Material(urpLit) { name = key + " Fallback URP" };
                        fallback.SetColor("_BaseColor", color);
                        fallback.SetFloat("_Smoothness", 0.18f);
                        AssetDatabase.CreateAsset(fallback, path);
                        missingFacadeMaterials.Add(key, fallback);
                    }
                    slots[i] = fallback;
                    changed = true;
                    continue;
                }
                if (original.shader == urpLit ||
                    (original.shader != null && original.shader.name.StartsWith("Universal Render Pipeline/")))
                    continue;

                if (!replacements.TryGetValue(original, out Material convertedMaterial))
                {
                    string sourcePath = AssetDatabase.GetAssetPath(original);
                    string safeName = string.IsNullOrEmpty(sourcePath) ? original.name : Path.GetFileNameWithoutExtension(sourcePath) + "_" + original.name;
                    safeName = string.Join("_", safeName.Split(Path.GetInvalidFileNameChars()));
                    string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + safeName + "_URP.mat");
                    convertedMaterial = new Material(urpLit) { name = original.name };

                    Texture baseTexture = original.HasProperty("_BaseMap") ? original.GetTexture("_BaseMap") :
                        original.HasProperty("_MainTex") ? original.GetTexture("_MainTex") : null;
                    Color baseColor = original.HasProperty("_BaseColor") ? original.GetColor("_BaseColor") :
                        original.HasProperty("_Color") ? original.GetColor("_Color") : Color.white;
                    convertedMaterial.SetTexture("_BaseMap", baseTexture);
                    convertedMaterial.SetColor("_BaseColor", baseColor);
                    if (original.HasProperty("_MainTex"))
                    {
                        convertedMaterial.SetTextureScale("_BaseMap", original.GetTextureScale("_MainTex"));
                        convertedMaterial.SetTextureOffset("_BaseMap", original.GetTextureOffset("_MainTex"));
                    }
                    if (original.HasProperty("_BumpMap")) convertedMaterial.SetTexture("_BumpMap", original.GetTexture("_BumpMap"));
                    if (original.HasProperty("_Metallic")) convertedMaterial.SetFloat("_Metallic", original.GetFloat("_Metallic"));
                    if (original.HasProperty("_Glossiness")) convertedMaterial.SetFloat("_Smoothness", original.GetFloat("_Glossiness"));
                    AssetDatabase.CreateAsset(convertedMaterial, path);
                    replacements.Add(original, convertedMaterial);
                    converted++;
                }
                slots[i] = convertedMaterial;
                changed = true;
            }
            if (changed)
            {
                Undo.RecordObject(renderer, "Convert scene material to URP");
                renderer.sharedMaterials = slots;
                EditorUtility.SetDirty(renderer);
            }
        }

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        Debug.Log("Converted " + converted + " incompatible materials and filled missing facade materials on " + missingFacadeMaterials.Count + " facade types. Protected building transforms and geometry were preserved.");
    }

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

    [MenuItem("Tools/City/Place Simulator at City Center")]
    public static void PlaceSimulatorAtCityCenter()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.path != "Assets/Scenes/SampleScene.unity")
        {
            Debug.LogError("Open SampleScene before placing the simulator rig.");
            return;
        }

        XROrigin origin = Object.FindAnyObjectByType<XROrigin>();
        Collider ground = FindWalkableGround();
        if (origin == null || ground == null)
        {
            Debug.LogError("Could not find both the XR Origin and walkable ground in SampleScene.");
            return;
        }

        Vector3 center = ground.bounds.center;
        Vector3 position = origin.transform.position;
        position.x = center.x;
        position.z = center.z;
        Undo.RecordObject(origin.transform, "Place simulator at city center");
        origin.transform.position = position;
        PrefabUtility.RecordPrefabInstancePropertyModifications(origin.transform);
        EditorUtility.SetDirty(origin.transform);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Moved XR Origin to ground center " + center.ToString("F2") + "; preserved rig height and heading.");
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

    [MenuItem("Tools/City/Frame Ground Plane in Scene View")]
    public static void FrameGroundPlaneInSceneView()
    {
        Collider ground = FindWalkableGround();
        SceneView view = SceneView.lastActiveSceneView;
        if (ground == null || view == null)
        {
            Debug.LogError("Could not find the ground collider or an active Scene view.");
            return;
        }

        view.pivot = ground.bounds.center;
        view.size = Mathf.Max(ground.bounds.size.x, ground.bounds.size.z) * 0.72f;
        view.rotation = Quaternion.Euler(32f, 35f, 0f);
        view.orthographic = false;
        view.Repaint();
        Debug.Log("Framed the full ground plane in the Scene view. The XR camera remains at ground center.");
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
            if (!GetRendererBounds(child.gameObject, out Bounds cityBounds))
                continue;

            if (cityBounds.Intersects(calgaryBounds) || cityBounds.Intersects(hasBounds))
                overlaps.Add(child.gameObject);
        }

        foreach (GameObject overlap in overlaps)
            Undo.DestroyObjectImmediate(overlap);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Removed " + overlaps.Count + " merged city objects intersecting CalgaryPublicBuilding or HAS-object. " +
                  "Both protected buildings and their transforms were left unchanged.");
    }

    [MenuItem("Tools/City/Create Sidewalks for Central Buildings")]
    public static void CreateFacadeSidewalks()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        Collider ground = FindWalkableGround();
        if (!scene.IsValid() || scene.path != "Assets/Scenes/SampleScene.unity" || ground == null)
        {
            Debug.LogError("Open SampleScene and ensure its ground collider is available before creating sidewalks.");
            return;
        }

        const string sidewalkRootName = "Generated Central Building Sidewalks";
        GameObject previous = GameObject.Find(sidewalkRootName);
        if (previous != null)
            Undo.DestroyObjectImmediate(previous);

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
        {
            Debug.LogError("URP Lit shader could not be found.");
            return;
        }

        const string materialPath = "Assets/Materials/Facade Sidewalk URP.mat";
        Material sidewalkMaterial = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (sidewalkMaterial == null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
                AssetDatabase.CreateFolder("Assets", "Materials");
            sidewalkMaterial = new Material(shader) { name = "Facade Sidewalk URP" };
            sidewalkMaterial.SetColor("_BaseColor", new Color(0.68f, 0.66f, 0.61f));
            sidewalkMaterial.SetFloat("_Smoothness", 0.12f);
            AssetDatabase.CreateAsset(sidewalkMaterial, materialPath);
        }

        GameObject sidewalkRoot = new GameObject(sidewalkRootName);
        Undo.RegisterCreatedObjectUndo(sidewalkRoot, "Create facade sidewalks");
        float groundY = ground.bounds.max.y;
        GameObject cityRoot = GameObject.Find(CityRootName);
        List<Bounds> roadBounds = new List<Bounds>();
        if (cityRoot != null)
        {
            foreach (Transform child in cityRoot.transform)
            {
                GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(child.gameObject) as GameObject;
                string path = source == null ? string.Empty : AssetDatabase.GetAssetPath(source);
                if (path.Contains("/Prefab/Roads/") && GetRendererBounds(child.gameObject, out Bounds bounds))
                    roadBounds.Add(bounds);
            }
        }

        string[] targetBuildings = { "CalgaryPublicBuilding", "CalgaryMunicipalBuilding", "HAS-object" };
        int created = 0;
        foreach (string targetName in targetBuildings)
        {
            GameObject root = GameObject.Find(targetName);
            if (root == null || !GetRendererBounds(root, out Bounds buildingBounds))
                continue;

            Vector3 center = buildingBounds.center;
            Vector3 cityCenter = ground.bounds.center;
            Bounds nearestRoad = default;
            float nearestRoadDistance = float.MaxValue;
            foreach (Bounds candidate in roadBounds)
            {
                float dx = Mathf.Max(0f, Mathf.Max(buildingBounds.min.x - candidate.max.x, candidate.min.x - buildingBounds.max.x));
                float dz = Mathf.Max(0f, Mathf.Max(buildingBounds.min.z - candidate.max.z, candidate.min.z - buildingBounds.max.z));
                float distance = dx * dx + dz * dz;
                if (distance < nearestRoadDistance)
                {
                    nearestRoadDistance = distance;
                    nearestRoad = candidate;
                }
            }

            float roadDx = roadBounds.Count == 0 ? 0f : nearestRoad.center.x - buildingBounds.center.x;
            float roadDz = roadBounds.Count == 0 ? 0f : nearestRoad.center.z - buildingBounds.center.z;
            bool frontOnZ = roadBounds.Count == 0
                ? buildingBounds.size.x >= buildingBounds.size.z
                : Mathf.Abs(roadDz) >= Mathf.Abs(roadDx);
            Vector3 sidewalkSize;
            if (frontOnZ)
            {
                float side = roadBounds.Count == 0 ? (cityCenter.z < center.z ? -1f : 1f) : (roadDz < 0f ? -1f : 1f);
                center.z = side < 0f ? buildingBounds.min.z - 1.15f : buildingBounds.max.z + 1.15f;
                sidewalkSize = new Vector3(buildingBounds.size.x + 1.5f, 0.16f, 2.3f);
            }
            else
            {
                float side = roadBounds.Count == 0 ? (cityCenter.x < center.x ? -1f : 1f) : (roadDx < 0f ? -1f : 1f);
                center.x = side < 0f ? buildingBounds.min.x - 1.15f : buildingBounds.max.x + 1.15f;
                sidewalkSize = new Vector3(2.3f, 0.16f, buildingBounds.size.z + 1.5f);
            }
            center.y = groundY + sidewalkSize.y * 0.5f;

            GameObject sidewalk = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Undo.RegisterCreatedObjectUndo(sidewalk, "Create facade sidewalk section");
            sidewalk.name = root.name + " Sidewalk";
            sidewalk.transform.SetParent(sidewalkRoot.transform, true);
            sidewalk.transform.position = center;
            sidewalk.transform.localScale = sidewalkSize;
            sidewalk.GetComponent<Renderer>().sharedMaterial = sidewalkMaterial;
            created++;
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("Created " + created + " sidewalk strips in front of the Calgary Public Building, Calgary Municipal Building, and HAS-object.");
    }

    [MenuItem("Tools/City/Fix Facade Materials and Lighting")]
    public static void FixFacadeMaterialsAndLighting()
    {
        Scene scene = EditorSceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.path != "Assets/Scenes/SampleScene.unity")
        {
            Debug.LogError("Open SampleScene before fixing facade materials and lighting.");
            return;
        }

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            Debug.LogError("URP Lit shader could not be found.");
            return;
        }

        string materialFolder = "Assets/Materials/Facade URP";
        if (!AssetDatabase.IsValidFolder("Assets/Materials"))
            AssetDatabase.CreateFolder("Assets", "Materials");
        if (!AssetDatabase.IsValidFolder(materialFolder))
            AssetDatabase.CreateFolder("Assets/Materials", "Facade URP");

        Dictionary<string, Color> mtlColors = ReadMtlColors("Assets/Models/facades.mtl");
        Dictionary<string, Material> remappedMaterials = new Dictionary<string, Material>();
        string[] modelGuids = AssetDatabase.FindAssets("t:Model", new[] { "Assets/Models" });
        int remapCount = 0;
        foreach (string guid in modelGuids)
        {
            string modelPath = AssetDatabase.GUIDToAssetPath(guid);
            if (!modelPath.EndsWith(".obj", System.StringComparison.OrdinalIgnoreCase))
                continue;

            ModelImporter importer = AssetImporter.GetAtPath(modelPath) as ModelImporter;
            if (importer == null)
                continue;

            bool changed = false;
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(modelPath))
            {
                Material sourceMaterial = asset as Material;
                if (sourceMaterial == null)
                    continue;

                if (!remappedMaterials.TryGetValue(sourceMaterial.name, out Material urpMaterial))
                {
                    string safeName = string.Join("_", sourceMaterial.name.Split(Path.GetInvalidFileNameChars()));
                    string materialPath = materialFolder + "/" + safeName + ".mat";
                    urpMaterial = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                    if (urpMaterial == null)
                    {
                        urpMaterial = new Material(urpLit) { name = sourceMaterial.name };
                        AssetDatabase.CreateAsset(urpMaterial, materialPath);
                    }
                    else
                    {
                        urpMaterial.shader = urpLit;
                    }

                    Color color = mtlColors.TryGetValue(sourceMaterial.name, out Color parsedColor)
                        ? parsedColor
                        : sourceMaterial.HasProperty("_Color") ? sourceMaterial.GetColor("_Color") : Color.white;
                    urpMaterial.SetColor("_BaseColor", color);
                    urpMaterial.SetFloat("_Smoothness", sourceMaterial.name.ToLowerInvariant().Contains("glass") ? 0.55f : 0.16f);
                    EditorUtility.SetDirty(urpMaterial);
                    remappedMaterials.Add(sourceMaterial.name, urpMaterial);
                }

                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(sourceMaterial), urpMaterial);
                changed = true;
                remapCount++;
            }

            if (changed)
                importer.SaveAndReimport();
        }

        int sceneRendererCount = 0;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (!root.name.StartsWith("Facade_"))
                continue;
            foreach (MeshRenderer sceneRenderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                MeshRenderer sourceRenderer = PrefabUtility.GetCorrespondingObjectFromSource(sceneRenderer) as MeshRenderer;
                if (sourceRenderer == null || sourceRenderer.sharedMaterials.Length == 0)
                    continue;

                Material[] sourceMaterials = sourceRenderer.sharedMaterials;
                bool allMapped = true;
                foreach (Material material in sourceMaterials)
                {
                    if (material == null || material.shader == null || !material.shader.name.StartsWith("Universal Render Pipeline/"))
                    {
                        allMapped = false;
                        break;
                    }
                }
                if (!allMapped)
                    continue;

                Undo.RecordObject(sceneRenderer, "Assign URP materials to facade instance");
                sceneRenderer.sharedMaterials = sourceMaterials;
                EditorUtility.SetDirty(sceneRenderer);
                sceneRendererCount++;
            }
        }

        Light[] sceneLights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
        bool boostedDirectional = false;
        foreach (Light sceneLight in sceneLights)
        {
            if (sceneLight.type != LightType.Directional)
                continue;
            Undo.RecordObject(sceneLight, "Brighten city directional light");
            sceneLight.intensity = Mathf.Max(sceneLight.intensity, 1.15f);
            boostedDirectional = true;
        }

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.42f, 0.45f, 0.49f);
        RenderSettings.ambientIntensity = 1.15f;
        RenderSettings.fog = false;

        const string hasMaterialPath = "Assets/Materials/HAS Building URP.mat";
        Material hasMaterial = AssetDatabase.LoadAssetAtPath<Material>(hasMaterialPath);
        if (hasMaterial == null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
                AssetDatabase.CreateFolder("Assets", "Materials");
            hasMaterial = new Material(urpLit) { name = "HAS Building URP" };
            hasMaterial.SetColor("_BaseColor", new Color(0.76f, 0.69f, 0.55f));
            hasMaterial.SetFloat("_Smoothness", 0.18f);
            AssetDatabase.CreateAsset(hasMaterial, hasMaterialPath);
        }

        GameObject hasBuilding = GameObject.Find("HAS-object");
        int hasRendererCount = 0;
        if (hasBuilding != null)
        {
            foreach (Renderer hasRenderer in hasBuilding.GetComponentsInChildren<Renderer>(true))
            {
                Undo.RecordObject(hasRenderer, "Add material to HAS building");
                Material[] materials = hasRenderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                    materials[i] = hasMaterial;
                if (materials.Length == 0)
                    materials = new[] { hasMaterial };
                hasRenderer.sharedMaterials = materials;
                EditorUtility.SetDirty(hasRenderer);
                hasRendererCount++;
            }
        }

        const string lightingRootName = "Generated City Fill Lights";
        GameObject oldLighting = GameObject.Find(lightingRootName);
        if (oldLighting != null)
            Undo.DestroyObjectImmediate(oldLighting);

        Collider ground = FindWalkableGround();
        Vector3 center = ground == null ? Vector3.zero : ground.bounds.center;
        float lightY = ground == null ? 4f : ground.bounds.max.y + 4f;
        GameObject lightingRoot = new GameObject(lightingRootName);
        Undo.RegisterCreatedObjectUndo(lightingRoot, "Add city fill lights");
        Vector2[] offsets = { new Vector2(-20f, -18f), new Vector2(20f, -18f), new Vector2(-20f, 18f), new Vector2(20f, 18f) };
        for (int i = 0; i < offsets.Length; i++)
        {
            GameObject lightObject = new GameObject("City Fill Light " + (i + 1));
            Undo.RegisterCreatedObjectUndo(lightObject, "Add city fill light");
            lightObject.transform.SetParent(lightingRoot.transform, false);
            lightObject.transform.position = new Vector3(center.x + offsets[i].x, lightY, center.z + offsets[i].y);
            Light fill = lightObject.AddComponent<Light>();
            fill.type = LightType.Point;
            fill.color = new Color(1f, 0.88f, 0.72f);
            fill.intensity = 7f;
            fill.range = 38f;
            fill.shadows = LightShadows.None;
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("Mapped " + remapCount + " facade model materials to URP Lit, reassigned " + sceneRendererCount + " facade scene renderers, added material to " + hasRendererCount + " HAS renderers, boosted directional light=" + boostedDirectional + ", and added four shadow-free city fill lights.");
    }

    private static Dictionary<string, Color> ReadMtlColors(string path)
    {
        Dictionary<string, Color> colors = new Dictionary<string, Color>();
        if (!File.Exists(path))
            return colors;

        string currentName = null;
        foreach (string rawLine in File.ReadAllLines(path))
        {
            string line = rawLine.Trim();
            if (line.StartsWith("newmtl "))
            {
                currentName = line.Substring(7).Trim();
                continue;
            }
            if (currentName == null || !line.StartsWith("Kd "))
                continue;

            string[] values = line.Substring(3).Split((char[])null, System.StringSplitOptions.RemoveEmptyEntries);
            if (values.Length < 3 || !float.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float r) ||
                !float.TryParse(values[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float g) ||
                !float.TryParse(values[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float b))
                continue;
            colors[currentName] = new Color(r, g, b, 1f);
        }
        return colors;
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
        Vector3 target = new Vector3(ground.bounds.center.x, ground.bounds.max.y, ground.bounds.center.z);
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
