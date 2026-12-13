using UnityEngine;
using UnityEditor;
using UnityEditor.Animations;

public static class BuildWallEffects
{
    const string Folder = "Assets/MTGWallEffects";
    static readonly string[] Colors = { "FCD459", "9D82F7", "03C1FE", "F59C16", "F3187E" };

    [MenuItem("Tools/Mind The Gap/Build Wall Effects")]
    static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) throw new System.Exception("URP Unlit shader missing.");
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "MTGWallEffects");
        Material[] palette = new Material[Colors.Length];
        for (int i = 0; i < palette.Length; i++)
        {
            string path = Folder + "/MTG_" + Colors[i] + ".mat";
            palette[i] = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (palette[i] != null) continue;
            ColorUtility.TryParseHtmlString("#" + Colors[i], out Color color);
            palette[i] = new Material(shader);
            palette[i].SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(palette[i], path);
        }
        Create("WallGlitch", false, palette);
        Create("WallMosaic", true, palette);
        AssetDatabase.SaveAssets();
        EditorGUIUtility.PingObject(AssetDatabase.LoadMainAssetAtPath(Folder));
        Debug.Log("Wall effects ready in " + Folder);
    }

    static void Create(string name, bool mosaic, Material[] palette)
    {
        string path = Folder + "/" + name;
        if (AssetDatabase.LoadMainAssetAtPath(path + ".prefab") != null) return;
        if (AssetDatabase.LoadMainAssetAtPath(path + ".anim") != null ||
            AssetDatabase.LoadMainAssetAtPath(path + ".controller") != null)
            throw new System.Exception("Existing animation or controller at " + path + ". Move it before rebuilding.");

        var root = new GameObject(name);
        try
        {
            var clip = new AnimationClip { name = name, frameRate = 30 };
            int blocks = 18;
            if (mosaic) blocks = 24;
            var random = new System.Random(411);
            for (int i = 0; i < blocks; i++)
            {
                var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(block.GetComponent<Collider>());
                block.name = "Block_" + i;
                block.transform.SetParent(root.transform, false);
                var renderer = block.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.sharedMaterial = palette[i % palette.Length];
                float end = 6;
                float step = 0.32f;
                var width = new AnimationCurve();
                var shift = new AnimationCurve();
                if (mosaic)
                {
                    end = 7;
                    step = 0.85f;
                    int col = i % 4;
                    int row = i / 4;
                    block.transform.localPosition = new Vector3((col - 1.5f) * 0.24f, (row - 2.5f) * 0.16f, 0);
                    block.transform.localScale = new Vector3(0, 0.154f, 1.04f);
                    float delay = (col + row) * 0.28f;
                    width.AddKey(0, 0);
                    width.AddKey(delay + 0.05f, 0);
                    width.AddKey(delay + 0.55f, 0.232f);
                    width.AddKey(end - delay - 0.55f, 0.232f);
                    width.AddKey(end - delay - 0.05f, 0);
                    width.AddKey(end, 0);
                }
                else
                {
                    block.transform.localPosition = new Vector3(0, (i - 8.5f) * 0.053f, 0);
                    block.transform.localScale = new Vector3(0, 0.018f + (i % 4) * 0.01f, 1.04f);
                    width.AddKey(0, 0);
                    for (float t = 0.12f; t < end - 0.1f; t += step)
                    {
                        float size = 0;
                        if (random.NextDouble() < 0.48)
                            size = (0.12f + (float)random.NextDouble() * 0.68f) * Mathf.Clamp01(Mathf.Min(t, end-t));
                        width.AddKey(t, size);
                        shift.AddKey(t, ((float)random.NextDouble() - 0.5f) * (0.96f - size));
                    }
                    width.AddKey(end, 0);
                    for (int k = 0; k < shift.length; k++)
                        AnimationUtility.SetKeyRightTangentMode(shift, k, AnimationUtility.TangentMode.Constant);
                    clip.SetCurve(block.name, typeof(Transform), "m_LocalPosition.x", shift);
                }
                clip.SetCurve(block.name, typeof(Transform), "m_LocalScale.x", width);
                var keys = new System.Collections.Generic.List<ObjectReferenceKeyframe>();
                for (float t = 0; t < end; t += step)
                    keys.Add(new ObjectReferenceKeyframe { time = t, value = palette[(i + keys.Count) % palette.Length] });
                var binding = EditorCurveBinding.PPtrCurve(block.name, typeof(MeshRenderer), "m_Materials.Array.data[0]");
                AnimationUtility.SetObjectReferenceCurve(clip, binding, keys.ToArray());
            }
            AssetDatabase.CreateAsset(clip, path + ".anim");
            var controller = AnimatorController.CreateAnimatorControllerAtPathWithClip(path + ".controller", clip);
            root.AddComponent<Animator>().runtimeAnimatorController = controller;
            root.AddComponent<WallAnomaly>().clip = clip;
            PrefabUtility.SaveAsPrefabAsset(root, path + ".prefab");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }
}
