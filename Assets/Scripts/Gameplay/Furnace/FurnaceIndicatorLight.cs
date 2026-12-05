using UnityEngine;

/// <summary>
/// Colours the furnace's indicator lens. Put it on the "IndicatorLens" object from the model
/// (or point <see cref="lens"/> at it) and give the lens an unlit or emissive material.
/// Uses a MaterialPropertyBlock, so each furnace can show its own colour without editing the material.
/// </summary>
public class FurnaceIndicatorLight : MonoBehaviour
{
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    [SerializeField] private Renderer lens;
    [SerializeField] private Color color = Color.green;
    [Tooltip("Multiplier for the emission colour (only visible if the material has emission enabled).")]
    [SerializeField, Min(0f)] private float glow = 2f;

    private MaterialPropertyBlock block;

    public Color Color
    {
        get => color;
        set => SetColor(value);
    }

    public void SetColor(Color newColor)
    {
        color = newColor;
        Apply();
    }

    private void Reset()
    {
        lens = GetComponent<Renderer>();
    }

    private void OnEnable() => Apply();

    private void OnValidate() => Apply();

    private void Apply()
    {
        if (lens == null)
            return;

        block ??= new MaterialPropertyBlock();
        lens.GetPropertyBlock(block);
        block.SetColor(BaseColorId, color);
        block.SetColor(ColorId, color);
        block.SetColor(EmissionColorId, color * glow);
        lens.SetPropertyBlock(block);
    }
}
