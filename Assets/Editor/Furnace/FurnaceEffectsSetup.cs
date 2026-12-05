using System.IO;
using UnityEditor;
using UnityEngine;

// Tools > Mind the Gap > Build Furnace Effects
// Creates Assets/Prefabs/Effects/FurnaceBurst.prefab (the door knockback) and a Prefab Variant of it,
// FurnaceProcessBurst (inside the furnace when resources burn). Then wires them onto the Furnace prefab. Existing effect prefabs are left alone so
// your tweaks survive; delete one to regenerate it.
public static class FurnaceEffectsSetup
{
    private const string Folder = "Assets/Prefabs/Effects";
    private const string BasePath = Folder + "/FurnaceBurst.prefab";
    private const string InsidePath = Folder + "/FurnaceProcessBurst.prefab";
    private const string FurnacePath = "Assets/Prefabs/Base/Furnace.prefab";
    private const string DefaultMaterialGuid = "456e2158124c0aa40bf9eceb850dfdb4";

    [MenuItem("Tools/Mind the Gap/Build Furnace Effects")]
    private static void Build()
    {
        if (!AssetDatabase.IsValidFolder(Folder))
            AssetDatabase.CreateFolder("Assets/Prefabs", "Effects");

        GameObject furnace = PrefabUtility.LoadPrefabContents(FurnacePath);
        try
        {
            var explosion = furnace.GetComponent<FurnaceExplosion>();
            var material = explosion != null
                ? new SerializedObject(explosion).FindProperty("fallbackParticleMaterial").objectReferenceValue as Material
                : null;
            if (material == null)
                material = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(DefaultMaterialGuid));

            var burst = LoadOrCreateBase(material);
            var inside = LoadOrCreateVariant(burst, InsidePath, ConfigureInside);

            if (explosion != null)
                SetReference(explosion, "effectPrefab", burst);

            var effects = furnace.GetComponent<FurnaceProcessEffects>();
            if (effects == null)
                effects = furnace.AddComponent<FurnaceProcessEffects>();
            SetReference(effects, "insidePrefab", inside);

            Transform zone = furnace.transform.Find("DepositZone");
            if (zone != null)
                SetReference(effects, "depositZone", zone.GetComponent<Collider>());

            PrefabUtility.SaveAsPrefabAsset(furnace, FurnacePath);
            Selection.activeObject = burst;
            Debug.Log("Furnace effects built in " + Folder + " and wired onto the Furnace prefab.", burst);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(furnace);
        }
    }

    private static FurnaceBurstEffect LoadOrCreateBase(Material material)
    {
        var existing = AssetDatabase.LoadAssetAtPath<FurnaceBurstEffect>(BasePath);
        if (existing != null)
            return existing;

        var temp = FurnaceBurstEffect.Build("FurnaceBurst", null, material);
        try
        {
            return PrefabUtility.SaveAsPrefabAsset(temp.gameObject, BasePath).GetComponent<FurnaceBurstEffect>();
        }
        finally
        {
            Object.DestroyImmediate(temp.gameObject);
        }
    }

    private static FurnaceBurstEffect LoadOrCreateVariant(FurnaceBurstEffect basePrefab, string path,
        System.Action<FurnaceBurstEffect> configure)
    {
        var existing = AssetDatabase.LoadAssetAtPath<FurnaceBurstEffect>(path);
        if (existing != null)
            return existing;

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab.gameObject);
        try
        {
            instance.name = Path.GetFileNameWithoutExtension(path);
            configure(instance.GetComponent<FurnaceBurstEffect>());
            return PrefabUtility.SaveAsPrefabAsset(instance, path).GetComponent<FurnaceBurstEffect>();
        }
        finally
        {
            Object.DestroyImmediate(instance);
        }
    }

    // Softer, rounder burst that fills the furnace instead of shooting out of the door.
    private static void ConfigureInside(FurnaceBurstEffect effect)
    {
        Tune(effect, "Burst", 12, new Vector2(0.08f, 0.16f), new Vector2(0.2f, 0.6f), ParticleSystemShapeType.Sphere, 0.2f);
        Tune(effect, "Sparks", 20, new Vector2(0.01f, 0.03f), new Vector2(0.5f, 1.4f), ParticleSystemShapeType.Sphere, 0.2f);
        Tune(effect, "Smoke", 8, new Vector2(0.1f, 0.18f), new Vector2(0.1f, 0.3f), ParticleSystemShapeType.Sphere, 0.2f);
        SetFlash(effect, 2.5f, 2f);
    }

    private static ParticleSystem Tune(FurnaceBurstEffect effect, string child, short count, Vector2 size,
        Vector2 speed, ParticleSystemShapeType shapeType, float radius)
    {
        Transform t = effect.transform.Find(child);
        if (t == null || !t.TryGetComponent(out ParticleSystem system))
            return null;

        var main = system.main;
        main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
        var emission = system.emission;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, count) });
        var shape = system.shape;
        shape.shapeType = shapeType;
        shape.radius = radius;
        PrefabUtility.RecordPrefabInstancePropertyModifications(system);
        return system;
    }

    private static void SetFlash(FurnaceBurstEffect effect, float intensity, float range)
    {
        var so = new SerializedObject(effect);
        so.FindProperty("flashIntensity").floatValue = intensity;
        so.ApplyModifiedProperties();

        Transform t = effect.transform.Find("Flash");
        if (t == null || !t.TryGetComponent(out Light light))
            return;
        if (intensity <= 0f)
        {
            t.gameObject.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(t.gameObject);
            return;
        }
        light.range = range;
        PrefabUtility.RecordPrefabInstancePropertyModifications(light);
    }

    private static void SetReference(Object target, string property, Object value)
    {
        var so = new SerializedObject(target);
        so.FindProperty(property).objectReferenceValue = value;
        so.ApplyModifiedProperties();
    }
}
