using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Builds the piece_overseer prefab, the seven extensions and the minion, and packs them into the "overseer" AssetBundle.
/// The models, texture atlas and icons come from the scripts in Overseer's models folder. Run headless:
/// Unity.exe -batchmode -projectPath . -executeMethod OverseerBundleBuilder.Build -quit -logFile build.log
/// </summary>
public static class OverseerBundleBuilder
{
    private const string BundleName = "overseer";
    private const string PrefabName = "piece_overseer";
    private const string GenDir = "Assets/Overseer";
    private const string ModelDir = "Assets/OverseerModels";
    private const string OutputDir = "Build"; // in the Unity project; copy the bundle to the assets folder of the mod
    private const int PieceLayer = 10; // Valheim's "piece" layer
    private const float EyeHeight = 1.88f;

    [MenuItem("Overseer/Build AssetBundle")]
    public static void Build()
    {
        AssetDatabase.Refresh();
        if (AssetDatabase.IsValidFolder(GenDir))
        {
            AssetDatabase.DeleteAsset(GenDir);
        }
        AssetDatabase.CreateFolder("Assets", "Overseer");

        Dictionary<string, Mesh> meshes = LoadModel(ModelDir + "/overseer_totem.obj");
        Texture2D atlas = LoadAtlas(ModelDir + "/overseer_atlas.png");

        Material bodyMat = SaveMaterial("ov_body", atlas, 0.08f);
        Material eyeMat = SaveMaterial("ov_eye", atlas, 0.6f, new Color(0.25f, 0.25f, 0.25f));
        Material glowMat = SaveMaterial("ov_glow", atlas, 0.6f, new Color(0.28f, 0.6f, 0.8f)); // iris and runes; the mod sets the level's colour
        Material stationGlow = SaveMaterial("ov_station_glow", atlas, 0.5f, new Color(0.7f, 0.7f, 0.7f)); // colours are in the atlas

        var root = new GameObject(PrefabName);
        var model = new GameObject("model");
        model.transform.SetParent(root.transform, false);
        Part(model, "body", meshes["body"], bodyMat, true);
        Part(model, "runes", meshes["runes"], glowMat, false);

        // The eye turns around its own centre, looking forward (+Z)
        var eye = new GameObject("eye");
        eye.transform.SetParent(model.transform, false);
        eye.transform.localPosition = new Vector3(0, EyeHeight, 0);
        Part(eye, "ball", meshes["eye"], eyeMat, true);
        Part(eye, "iris", meshes["iris"], glowMat, false);

        var glow = new GameObject("glow");
        glow.transform.SetParent(eye.transform, false);
        glow.transform.localPosition = new Vector3(0, 0, 0.45f);
        Light light = glow.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(0.35f, 0.75f, 1f);
        light.range = 3.5f;
        light.intensity = 1.2f;
        light.shadows = LightShadows.None;

        // Colliders on the piece layer
        var colliders = new GameObject("collider");
        colliders.transform.SetParent(root.transform, false);
        CapsuleCollider capsule = colliders.AddComponent<CapsuleCollider>();
        capsule.center = new Vector3(0, 0.95f, 0);
        capsule.height = 1.9f;
        capsule.radius = 0.18f;
        SphereCollider eyeCol = colliders.AddComponent<SphereCollider>();
        eyeCol.center = new Vector3(0, EyeHeight, 0);
        eyeCol.radius = 0.32f;

        SetLayer(root, PieceLayer);

        // Valheim components
        ZNetView view = root.AddComponent<ZNetView>();
        view.m_persistent = true;

        Piece piece = root.AddComponent<Piece>();
        piece.m_name = "$ov_piece_name";
        piece.m_description = "$ov_piece_desc";
        piece.m_category = Piece.PieceCategory.Misc;
        piece.m_icon = DrawEyeIcon();

        WearNTear wear = root.AddComponent<WearNTear>();
        wear.m_new = model;
        wear.m_health = 400f;
        wear.m_materialType = WearNTear.MaterialType.Wood;
        wear.m_noRoofWear = true;

        string prefabPath = GenDir + "/" + PrefabName + ".prefab";
        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);

        var prefabs = new List<string> { prefabPath };
        foreach (string name in new[] { "tally", "guck", "horn", "drum", "wisp", "engine", "frost" })
        {
            prefabs.Add(BuildStation(name, bodyMat, stationGlow));
        }
        prefabs.Add(BuildMinion(atlas, stationGlow));
        AssetDatabase.SaveAssets();

        string tmp = Path.Combine(Path.GetTempPath(), "OverseerBundleBuild");
        Directory.CreateDirectory(tmp);
        var builds = new[] { new AssetBundleBuild { assetBundleName = BundleName, assetNames = prefabs.ToArray() } };
        AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(tmp, builds,
            BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.ForceRebuildAssetBundle,
            BuildTarget.StandaloneWindows64);
        if (manifest == null)
        {
            throw new System.Exception("AssetBundle build failed");
        }

        Directory.CreateDirectory(OutputDir);
        File.Copy(Path.Combine(tmp, BundleName), Path.Combine(OutputDir, BundleName), true);
        Debug.Log("[Overseer] Bundle written to " + Path.Combine(OutputDir, BundleName));
    }

    /// <summary>One extension: a body and a glowing part, a light where it is a light source, and a collider to fit.</summary>
    private static string BuildStation(string name, Material bodyMat, Material glowMat)
    {
        Dictionary<string, Mesh> meshes = LoadModel(ModelDir + "/station_" + name + ".obj");
        var root = new GameObject("piece_overseer_" + name);
        var model = new GameObject("model");
        model.transform.SetParent(root.transform, false);
        Part(model, "body", meshes["body"], bodyMat, true);
        Part(model, "glow", meshes["glow"], glowMat, false);

        // Unity mirrors the model's x
        if (name == "guck") AddLight(model, new Vector3(-0.2f, 0.78f, 0), new Color(0.45f, 0.9f, 0.2f));
        if (name == "wisp") AddLight(model, new Vector3(0, 0.95f, 0.2f), new Color(0.85f, 0.95f, 1f));
        if (name == "engine") AddLight(model, new Vector3(0, 0.35f, 0.5f), new Color(1f, 0.45f, 0.1f));
        if (name == "frost") AddLight(model, new Vector3(0, 0.75f, 0.35f), new Color(0.4f, 0.95f, 1f));

        Bounds b = meshes["body"].bounds;
        var colliders = new GameObject("collider");
        colliders.transform.SetParent(root.transform, false);
        if (name == "tally" || name == "guck" || name == "wisp")
        {
            CapsuleCollider capsule = colliders.AddComponent<CapsuleCollider>();
            capsule.center = new Vector3(name == "guck" ? 0.1f : 0f, b.max.y / 2f, 0);
            capsule.height = b.max.y;
            capsule.radius = name == "wisp" ? 0.2f : 0.14f;
        }
        else
        {
            BoxCollider box = colliders.AddComponent<BoxCollider>();
            box.center = new Vector3(b.center.x, b.max.y / 2f, b.center.z);
            box.size = new Vector3(b.size.x * 0.8f, b.max.y, b.size.z * 0.8f);
        }

        SetLayer(root, PieceLayer);

        ZNetView view = root.AddComponent<ZNetView>();
        view.m_persistent = true;

        Piece piece = root.AddComponent<Piece>();
        piece.m_name = "$ov_ext_" + name;
        piece.m_description = "$ov_ext_" + name + "_desc";
        piece.m_category = Piece.PieceCategory.Misc;
        piece.m_icon = LoadSprite(ModelDir + "/icon_" + name + ".png");

        WearNTear wear = root.AddComponent<WearNTear>();
        wear.m_new = model;
        wear.m_health = 1000f; // the mod sets it per level
        wear.m_materialType = WearNTear.MaterialType.Wood;
        wear.m_noRoofWear = true;

        string path = GenDir + "/" + root.name + ".prefab";
        PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return path;
    }

    /// <summary>
    /// The minion: one skinned mesh on six stiff bones, the seven hats (one per extension) and a torch. No game components
    /// and no animations; the mod moves the bones itself.
    /// </summary>
    private static string BuildMinion(Texture2D atlas, Material hatGlow)
    {
        Dictionary<string, Mesh> meshes = LoadModel(ModelDir + "/minion.obj", true);
        // Its own material: the game's piece shader goes on ov_body, and is for things that stand still.
        Material skinMat = SaveMaterial("ov_minion", atlas, 0.08f);
        Material glowMat = SaveMaterial("ov_minion_glow", atlas, 0.6f, new Color(0.28f, 0.6f, 0.8f)); // eye and runes; the mod tints them

        var root = new GameObject("ov_minion");
        Transform rig = Child(root.transform, "rig", Vector3.zero);
        // Joints in the model's space, as in build_minion.py, but with Unity's axes: (-x, z, -y).
        var joints = new Dictionary<string, Vector3>
        {
            ["body"] = new Vector3(0f, 0.27f, 0f), ["head"] = new Vector3(0f, 0.535f, 0.01f),
            ["arm_l"] = new Vector3(-0.135f, 0.475f, 0f), ["arm_r"] = new Vector3(0.135f, 0.475f, 0f),
            ["leg_l"] = new Vector3(-0.07f, 0.27f, 0f), ["leg_r"] = new Vector3(0.07f, 0.27f, 0f)
        };
        string[] names = { "body", "head", "arm_l", "arm_r", "leg_l", "leg_r" };
        var bones = new Transform[names.Length];
        var binds = new Matrix4x4[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            bool limb = i > 0 && i < 4;
            bones[i] = Child(limb ? bones[0] : rig, names[i], joints[names[i]] - (limb ? joints["body"] : Vector3.zero));
            binds[i] = Matrix4x4.Translate(-joints[names[i]]);
        }

        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var tangents = new List<Vector4>();
        var uvs = new List<Vector2>();
        var weights = new List<BoneWeight>();
        var triangles = new[] { new List<int>(), new List<int>() };
        for (int glow = 0; glow < 2; glow++)
        {
            for (int i = 0; i < names.Length; i++)
            {
                if (!meshes.TryGetValue(names[i] + (glow == 1 ? "_glow" : ""), out Mesh part)) continue;
                foreach (int t in part.triangles) triangles[glow].Add(t + vertices.Count);
                vertices.AddRange(part.vertices);
                normals.AddRange(part.normals);
                tangents.AddRange(part.tangents);
                uvs.AddRange(part.uv);
                for (int v = 0; v < part.vertexCount; v++) weights.Add(new BoneWeight { boneIndex0 = i, weight0 = 1f });
            }
        }

        var body = new Mesh { name = "minion_body" };
        body.SetVertices(vertices);
        body.SetNormals(normals);
        body.SetTangents(tangents);
        body.SetUVs(0, uvs);
        body.subMeshCount = 2;
        body.SetTriangles(triangles[0], 0);
        body.SetTriangles(triangles[1], 1);
        body.boneWeights = weights.ToArray();
        body.bindposes = binds;
        body.RecalculateBounds();
        AssetDatabase.CreateAsset(body, GenDir + "/minion_body.asset");

        SkinnedMeshRenderer skin = Child(root.transform, "skin", Vector3.zero).gameObject.AddComponent<SkinnedMeshRenderer>();
        skin.sharedMesh = body;
        skin.bones = bones;
        skin.sharedMaterials = new[] { skinMat, glowMat };
        skin.quality = SkinQuality.Bone1;
        skin.localBounds = new Bounds(new Vector3(0f, 0.6f, 0f), new Vector3(1.4f, 1.8f, 1.4f)); // arms up and hopping included
        skin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

        // One hat is worn; the others wait in "hats", switched off, for the mod to pick their mesh.
        Transform hats = Child(root.transform, "hats", Vector3.zero);
        foreach (string name in new[] { "tally", "guck", "horn", "drum", "wisp", "engine", "frost" })
        {
            Prop(Child(hats, name, Vector3.zero), TwoPart("hat_" + name, meshes, joints["head"]), skinMat, hatGlow);
        }

        hats.gameObject.SetActive(false);
        Prop(Child(bones[1], "hat", Vector3.zero), AssetDatabase.LoadAssetAtPath<Mesh>(GenDir + "/hat_tally.asset"), skinMat, hatGlow);

        // Hands: where the arms end.
        var hand = new Vector3(0.08f, -0.29f, 0.055f);
        Child(bones[3], "hand", hand);
        Transform torch = Child(Child(bones[2], "hand", new Vector3(-hand.x, hand.y, hand.z)), "torch", Vector3.zero);
        Prop(torch, TwoPart("torch", meshes, Vector3.zero), skinMat, hatGlow);
        Light light = Child(torch, "light", new Vector3(0f, 0.4f, 0f)).gameObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.6f, 0.25f);
        light.range = 5f;
        light.intensity = 1.1f;
        light.shadows = LightShadows.None;
        light.enabled = false;
        torch.gameObject.SetActive(false);

        string path = GenDir + "/" + root.name + ".prefab";
        PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return path;
    }

    private static Transform Child(Transform parent, string name, Vector3 at)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = at;
        return go.transform;
    }

    private static void Prop(Transform at, Mesh mesh, Material mat, Material glow)
    {
        at.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer r = at.gameObject.AddComponent<MeshRenderer>();
        r.sharedMaterials = mesh.subMeshCount > 1 ? new[] { mat, glow } : new[] { mat };
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    /// <summary>A part and its glowing bits as one mesh with a submesh each, around this origin.</summary>
    private static Mesh TwoPart(string name, Dictionary<string, Mesh> meshes, Vector3 origin)
    {
        var parts = new List<CombineInstance> { new CombineInstance { mesh = meshes[name], transform = Matrix4x4.Translate(-origin) } };
        if (meshes.TryGetValue(name + "_glow", out Mesh glow))
        {
            parts.Add(new CombineInstance { mesh = glow, transform = Matrix4x4.Translate(-origin) });
        }

        var mesh = new Mesh { name = name };
        mesh.CombineMeshes(parts.ToArray(), false, true);
        mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh, GenDir + "/" + name + ".asset");
        return mesh;
    }

    /// <summary>A small light without shadows, which the game turns off at a distance.</summary>
    private static void AddLight(GameObject model, Vector3 pos, Color color)
    {
        var go = new GameObject("light");
        go.transform.SetParent(model.transform, false);
        go.transform.localPosition = pos;
        Light light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = color;
        light.range = 4f;
        light.intensity = 1f;
        light.shadows = LightShadows.None;
        go.AddComponent<LightLod>();
    }

    /// <summary>The model's meshes by name, imported without materials, and without a CPU copy unless asked for one.</summary>
    private static Dictionary<string, Mesh> LoadModel(string path, bool readable = false)
    {
        var importer = (ModelImporter)AssetImporter.GetAtPath(path);
        importer.materialImportMode = ModelImporterMaterialImportMode.None;
        importer.importNormals = ModelImporterNormals.Import;
        importer.importTangents = ModelImporterTangents.CalculateMikk;
        importer.isReadable = readable;
        importer.SaveAndReimport();

        var meshes = new Dictionary<string, Mesh>();
        foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
        {
            if (asset is Mesh mesh)
            {
                meshes[mesh.name] = mesh;
                Debug.Log("[Overseer] Mesh " + mesh.name + ": " + mesh.GetIndexCount(0) / 3 + " tris, bounds " + mesh.bounds);
            }
        }

        return meshes;
    }

    private static Texture2D LoadAtlas(string path)
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = true;
        importer.alphaSource = TextureImporterAlphaSource.None;
        importer.mipmapEnabled = true;
        importer.filterMode = FilterMode.Point;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    private static void Part(GameObject parent, string name, Mesh mesh, Material mat, bool shadow)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent.transform, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = shadow ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private static Material SaveMaterial(string name, Texture2D atlas, float smoothness, Color? emission = null)
    {
        var mat = new Material(Shader.Find("Standard")) { name = name, color = Color.white, mainTexture = atlas };
        mat.SetFloat("_Glossiness", smoothness);
        if (emission.HasValue)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetTexture("_EmissionMap", atlas);
            mat.SetColor("_EmissionColor", emission.Value);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        AssetDatabase.CreateAsset(mat, GenDir + "/" + name + ".mat");
        return mat;
    }

    private static void SetLayer(GameObject go, int layer)
    {
        go.layer = layer;
        foreach (Transform child in go.transform)
        {
            SetLayer(child.gameObject, layer);
        }
    }

    /// <summary>Draws a solid black circle with a transparent slit pupil on a transparent 128px PNG and imports it as the piece icon.</summary>
    private static Sprite DrawEyeIcon()
    {
        const int size = 128;
        string path = GenDir + "/ov_icon.png";
        var c = new Vector2(size / 2f, size / 2f);

        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f) - c;
                float pupil = (new Vector2(p.x / 11f, p.y / 40f).magnitude - 1f) * 11f;
                float shape = Mathf.Max(p.magnitude - 54f, -pupil);
                pixels[y * size + x] = new Color32(0, 0, 0, (byte)(Mathf.Clamp01(0.5f - shape) * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(path);
        return LoadSprite(path);
    }

    private static Sprite LoadSprite(string path)
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }
}
