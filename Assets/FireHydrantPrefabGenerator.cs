// Assets/Editor/FireHydrantPrefabGenerator.cs
// 메뉴: Tools > Fire Hydrant > Prefab Generator...  /  Quick Create (Red + Yellow)
// 기본 도형(Primitive)으로 지상식 소화전을 조립해서 머티리얼·메시·프리팹 에셋으로 저장합니다.
// Built-in / URP / HDRP 모두 자동 대응.
#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public class FireHydrantPrefabGenerator : EditorWindow
{
    // ───────────────────────── 설정 ─────────────────────────
    [System.Serializable]
    public class Settings
    {
        public string prefabName = "FireHydrant_Red";
        public string folder = "Assets/Prefabs/FireHydrant";
        public Color bodyColor = new Color(0.78f, 0.08f, 0.06f);   // 몸통
        public Color capColor = new Color(0.78f, 0.08f, 0.06f);    // 노즐 캡·돔
        public Color metalColor = new Color(0.22f, 0.22f, 0.24f);  // 볼트·너트
        public bool reflectiveBand = true;                         // 몸통 반사띠
        public Color bandColor = new Color(0.95f, 0.95f, 0.95f);
        public bool mergeMeshes = true;    // 하나의 메시로 합치기 (드로우콜 ↓)
        public bool addCollider = true;    // 루트에 CapsuleCollider
        public bool markStatic = true;
        public float scale = 1f;           // 기본 높이 약 0.84m
    }

    Settings s = new Settings();

    [MenuItem("Tools/Fire Hydrant/Prefab Generator...")]
    static void Open() => GetWindow<FireHydrantPrefabGenerator>("Fire Hydrant");

    [MenuItem("Tools/Fire Hydrant/Quick Create (Red + Yellow)")]
    static void QuickCreate()
    {
        var red = new Settings();
        Build(red);

        var yellow = new Settings
        {
            prefabName = "FireHydrant_Yellow",
            bodyColor = new Color(0.95f, 0.75f, 0.05f),
            capColor = new Color(0.85f, 0.12f, 0.08f),
            reflectiveBand = false
        };
        var prefab = Build(yellow);
        Selection.activeObject = prefab;
        EditorGUIUtility.PingObject(prefab);
    }

    void OnGUI()
    {
        EditorGUILayout.LabelField("소화전 프리팹 생성기", EditorStyles.boldLabel);
        EditorGUILayout.Space();

        s.prefabName = EditorGUILayout.TextField("Prefab Name", s.prefabName);
        s.folder = EditorGUILayout.TextField("Save Folder", s.folder);
        s.scale = EditorGUILayout.Slider("Scale", s.scale, 0.1f, 5f);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Colors", EditorStyles.boldLabel);
        s.bodyColor = EditorGUILayout.ColorField("Body", s.bodyColor);
        s.capColor = EditorGUILayout.ColorField("Caps / Dome", s.capColor);
        s.metalColor = EditorGUILayout.ColorField("Bolts / Nuts", s.metalColor);
        s.reflectiveBand = EditorGUILayout.Toggle("Reflective Band", s.reflectiveBand);
        using (new EditorGUI.DisabledScope(!s.reflectiveBand))
            s.bandColor = EditorGUILayout.ColorField("Band", s.bandColor);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Options", EditorStyles.boldLabel);
        s.mergeMeshes = EditorGUILayout.Toggle("Merge Into One Mesh", s.mergeMeshes);
        s.addCollider = EditorGUILayout.Toggle("Add Collider", s.addCollider);
        s.markStatic = EditorGUILayout.Toggle("Mark Static", s.markStatic);

        EditorGUILayout.Space();
        if (GUILayout.Button("Create Prefab", GUILayout.Height(32)))
        {
            var prefab = Build(s);
            Selection.activeObject = prefab;
            EditorGUIUtility.PingObject(prefab);
        }
    }

    // ───────────────────────── 생성 ─────────────────────────
    public static GameObject Build(Settings s)
    {
        string matFolder = $"{s.folder}/Materials";
        string meshFolder = $"{s.folder}/Meshes";
        EnsureFolder(s.folder);
        EnsureFolder(matFolder);
        if (s.mergeMeshes) EnsureFolder(meshFolder);

        var mBody  = GetMat(matFolder, $"{s.prefabName}_Body",  s.bodyColor,  0.1f, 0.55f);
        var mCap   = GetMat(matFolder, $"{s.prefabName}_Cap",   s.capColor,   0.1f, 0.6f);
        var mMetal = GetMat(matFolder, $"{s.prefabName}_Metal", s.metalColor, 0.9f, 0.45f);
        var mBand  = s.reflectiveBand ? GetMat(matFolder, $"{s.prefabName}_Band", s.bandColor, 0f, 0.8f) : null;

        // 임시 조립용 오브젝트
        var root = new GameObject(s.prefabName);
        var model = new GameObject("Model").transform;
        model.SetParent(root.transform, false);
        model.localScale = Vector3.one * s.scale;

        BuildModel(model, mBody, mCap, mMetal, mBand);

        GameObject final;
        if (s.mergeMeshes)
        {
            final = MergeToSingleMesh(root, $"{meshFolder}/{s.prefabName}_Mesh.asset", s.prefabName);
            Object.DestroyImmediate(root);
        }
        else
        {
            final = root;
        }

        if (s.addCollider)
        {
            var col = final.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 0.42f, 0f) * s.scale;
            col.height = 0.84f * s.scale;
            col.radius = 0.21f * s.scale;
        }

        if (s.markStatic)
            foreach (var t in final.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, (StaticEditorFlags)~0);

        string prefabPath = $"{s.folder}/{s.prefabName}.prefab";
        var prefab = PrefabUtility.SaveAsPrefabAsset(final, prefabPath);
        Object.DestroyImmediate(final);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[FireHydrant] 생성 완료: {prefabPath}");
        return prefab;
    }

    // 소화전 형태 (단위: m, 피벗 = 바닥 중앙, 정면 토출구 = +Z)
    static void BuildModel(Transform p, Material body, Material cap, Material metal, Material band)
    {
        // 바닥 플랜지 + 볼트
        Cyl(p, "BaseFlange", new Vector3(0, 0.03f, 0), 0.42f, 0.06f, Vector3.zero, body);
        Ring(p, "BaseBolt", 6, 0.18f, 0.07f, 0.035f, 0.02f, metal);

        // 하부 몸통
        Cyl(p, "Body", new Vector3(0, 0.31f, 0), 0.30f, 0.50f, Vector3.zero, body);
        Cyl(p, "BodyRibLow", new Vector3(0, 0.10f, 0), 0.32f, 0.03f, Vector3.zero, body);

        // 반사띠
        if (band != null)
            Cyl(p, "ReflectiveBand", new Vector3(0, 0.20f, 0), 0.305f, 0.05f, Vector3.zero, band);

        // 상부 플랜지 + 볼트
        Cyl(p, "UpperFlange", new Vector3(0, 0.565f, 0), 0.36f, 0.04f, Vector3.zero, body);
        Ring(p, "UpperBolt", 6, 0.165f, 0.595f, 0.03f, 0.02f, metal);

        // 상부 배럴 + 돔 + 상단 너트
        Cyl(p, "Barrel", new Vector3(0, 0.64f, 0), 0.27f, 0.12f, Vector3.zero, body);
        Part(p, PrimitiveType.Sphere, "Dome", new Vector3(0, 0.70f, 0), new Vector3(0.27f, 0.22f, 0.27f), Vector3.zero, cap);
        Cyl(p, "OperatingNutBase", new Vector3(0, 0.80f, 0), 0.10f, 0.03f, Vector3.zero, cap);
        Cyl(p, "OperatingNut", new Vector3(0, 0.825f, 0), 0.06f, 0.035f, Vector3.zero, metal);

        // 좌우 방수구 (±X)
        foreach (float dir in new[] { 1f, -1f })
        {
            string side = dir > 0 ? "R" : "L";
            var rot = new Vector3(0, 0, 90);
            Cyl(p, $"SideNozzle_{side}",    new Vector3(0.20f * dir, 0.44f, 0), 0.10f, 0.14f,  rot, body);
            Cyl(p, $"SideCap_{side}",       new Vector3(0.28f * dir, 0.44f, 0), 0.125f, 0.04f, rot, cap);
            Cyl(p, $"SideCapNut_{side}",    new Vector3(0.31f * dir, 0.44f, 0), 0.05f, 0.03f,  rot, metal);
        }

        // 정면 대형 방수구 (+Z)
        var frot = new Vector3(90, 0, 0);
        Cyl(p, "PumperNozzle",   new Vector3(0, 0.38f, 0.19f),  0.15f, 0.12f,  frot, body);
        Cyl(p, "PumperCap",      new Vector3(0, 0.38f, 0.265f), 0.175f, 0.045f, frot, cap);
        Cyl(p, "PumperCapNut",   new Vector3(0, 0.38f, 0.30f),  0.06f, 0.035f, frot, metal);
    }

    // ───────────────────────── 헬퍼 ─────────────────────────
    static GameObject Part(Transform parent, PrimitiveType type, string name,
                           Vector3 pos, Vector3 scale, Vector3 euler, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localEulerAngles = euler;
        go.transform.localScale = scale;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }

    // Unity 기본 Cylinder는 높이 2, 지름 1 → scale.y = height / 2
    static GameObject Cyl(Transform parent, string name, Vector3 center, float diameter, float height,
                          Vector3 euler, Material mat)
        => Part(parent, PrimitiveType.Cylinder, name, center,
                new Vector3(diameter, height * 0.5f, diameter), euler, mat);

    static void Ring(Transform parent, string name, int count, float radius, float y,
                     float diameter, float height, Material mat)
    {
        for (int i = 0; i < count; i++)
        {
            float a = i * Mathf.PI * 2f / count + Mathf.PI / count;
            var pos = new Vector3(Mathf.Cos(a) * radius, y, Mathf.Sin(a) * radius);
            Cyl(parent, $"{name}_{i}", pos, diameter, height, Vector3.zero, mat);
        }
    }

    static GameObject MergeToSingleMesh(GameObject src, string meshPath, string name)
    {
        var toLocal = src.transform.worldToLocalMatrix;
        var groups = new Dictionary<Material, List<CombineInstance>>();

        foreach (var mr in src.GetComponentsInChildren<MeshRenderer>())
        {
            var mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            var mat = mr.sharedMaterial;
            if (!groups.TryGetValue(mat, out var list)) groups[mat] = list = new List<CombineInstance>();
            list.Add(new CombineInstance { mesh = mf.sharedMesh, transform = toLocal * mf.transform.localToWorldMatrix });
        }

        var materials = new List<Material>();
        var subMeshes = new List<Mesh>();
        foreach (var kv in groups)
        {
            var m = new Mesh();
            m.CombineMeshes(kv.Value.ToArray(), true, true);
            subMeshes.Add(m);
            materials.Add(kv.Key);
        }

        var merged = new Mesh { name = $"{name}_Mesh" };
        merged.CombineMeshes(subMeshes.Select(m => new CombineInstance { mesh = m, transform = Matrix4x4.identity }).ToArray(),
                             false, false);
        merged.RecalculateBounds();
        foreach (var m in subMeshes) Object.DestroyImmediate(m);

        // 기존 메시 에셋이 있으면 GUID 유지하며 덮어쓰기
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        Mesh meshAsset;
        if (existing != null)
        {
            EditorUtility.CopySerialized(merged, existing);
            existing.name = merged.name;
            Object.DestroyImmediate(merged);
            meshAsset = existing;
            EditorUtility.SetDirty(existing);
        }
        else
        {
            AssetDatabase.CreateAsset(merged, meshPath);
            meshAsset = merged;
        }

        var go = new GameObject(name);
        go.AddComponent<MeshFilter>().sharedMesh = meshAsset;
        go.AddComponent<MeshRenderer>().sharedMaterials = materials.ToArray();
        return go;
    }

    static Material GetMat(string folder, string name, Color color, float metallic, float smoothness)
    {
        string path = $"{folder}/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(FindLitShader()) { name = name };
            AssetDatabase.CreateAsset(mat, path);
        }

        mat.color = color;
        if (mat.HasProperty("_BaseColor"))  mat.SetColor("_BaseColor", color);   // URP / HDRP
        if (mat.HasProperty("_Color"))      mat.SetColor("_Color", color);       // Built-in
        if (mat.HasProperty("_Metallic"))   mat.SetFloat("_Metallic", metallic);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Shader FindLitShader()
    {
        var rp = GraphicsSettings.currentRenderPipeline;
        if (rp != null && rp.defaultMaterial != null) return rp.defaultMaterial.shader;
        return Shader.Find("Universal Render Pipeline/Lit")
            ?? Shader.Find("HDRP/Lit")
            ?? Shader.Find("Standard");
    }

    static void EnsureFolder(string path)
    {
        path = path.Replace('\\', '/').TrimEnd('/');
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
#endif
