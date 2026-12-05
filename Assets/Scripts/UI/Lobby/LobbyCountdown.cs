using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class LobbyCountdown : MonoBehaviour
{
    [SerializeField] private Renderer tunnel;
    [SerializeField] private ParticleSystem particles;
    [SerializeField] private Material pyramidMaterial;
    [SerializeField] private TMP_FontAsset numberFont;
    [SerializeField] private Color numberColor = new Color32(255, 243, 214, 255);
    [SerializeField] private Color frontTint = new Color32(119, 98, 141, 255);
    [SerializeField] private Color rightTint = new Color32(99, 70, 135, 255);
    [SerializeField] private Color leftTint = new Color32(79, 53, 111, 255);

    private static readonly int PhaseOffset = Shader.PropertyToID("_PhaseOffset");
    private static readonly int BlackRadius = Shader.PropertyToID("_BlackRadius");
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    private MaterialPropertyBlock tunnelProperties;
    private GameObject pyramid;
    private Mesh pyramidMesh;

    public void Render(Transform canvas, float elapsed)
    {
        if (pyramid == null)
            CreatePyramid(canvas);

        pyramid.SetActive(elapsed < 3.45f);

        // Each turn starts on the beat and finishes quickly enough to read the number.
        int beat = Mathf.Min(Mathf.FloorToInt(elapsed), 3);
        float turn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((elapsed - beat) / 0.26f));
        float turns = beat == 0 ? 0f : beat - 1 + turn;
        pyramid.transform.localRotation = Quaternion.Euler(0f, turns * 120f, 0f);
        float exit = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((elapsed - 3f) / 0.45f));
        pyramid.transform.localScale = Vector3.one * (1f - exit);

        if (particles != null)
            particles.gameObject.SetActive(elapsed < 3f);

        // Add accumulated travel, so accelerating never jumps to a new band position.
        float travel = 0.28f * elapsed * elapsed;
        float wipe = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((elapsed - 2.65f) / 0.8f));
        SetTunnel(travel, Mathf.Lerp(-0.02f, 1.2f, wipe));
    }

    public void Clear()
    {
        if (pyramid == null || !pyramid.activeSelf && tunnelProperties == null)
            return;

        pyramid.SetActive(false);
        if (particles != null)
            particles.gameObject.SetActive(true);
        SetTunnel(0f, -1f);
        tunnelProperties = null;
    }

    private void SetTunnel(float travel, float blackRadius)
    {
        if (tunnel == null)
            return;

        tunnelProperties ??= new MaterialPropertyBlock();
        tunnel.GetPropertyBlock(tunnelProperties);
        tunnelProperties.SetFloat(PhaseOffset, travel);
        tunnelProperties.SetFloat(BlackRadius, blackRadius);
        tunnel.SetPropertyBlock(tunnelProperties);
    }

    private void CreatePyramid(Transform canvas)
    {
        pyramid = new GameObject("Countdown Pyramid", typeof(MeshFilter), typeof(MeshRenderer));
        pyramid.transform.SetParent(canvas, false);
        pyramid.transform.localPosition = new Vector3(0f, 0f, -30f);

        Vector3 tip = Vector3.up * 128f;
        var ring = new Vector3[3];
        for (int i = 0; i < ring.Length; i++)
        {
            float angle = (120f * i - 60f) * Mathf.Deg2Rad;
            ring[i] = new Vector3(150f * Mathf.Sin(angle), -76f, -150f * Mathf.Cos(angle));
        }

        pyramidMesh = new Mesh { name = "Triangular Countdown Pyramid" };
        pyramidMesh.vertices = new[] { ring[0], ring[1], ring[2], tip };
        pyramidMesh.subMeshCount = 4;

        var renderer = pyramid.GetComponent<MeshRenderer>();
        renderer.sharedMaterials = new[] { pyramidMaterial, pyramidMaterial, pyramidMaterial, pyramidMaterial };
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        var faceProps = new MaterialPropertyBlock();
        Color[] faceColors = { frontTint, rightTint, leftTint, leftTint };
        for (int face = 0; face < 3; face++)
        {
            int next = (face + 1) % 3;
            pyramidMesh.SetTriangles(new[] { face, 3, next }, face);
            AddNumber(3 - face, ring[face], ring[next], tip);
        }

        pyramidMesh.SetTriangles(new[] { 0, 1, 2 }, 3);
        pyramidMesh.RecalculateBounds();
        pyramid.GetComponent<MeshFilter>().sharedMesh = pyramidMesh;

        for (int face = 0; face < faceColors.Length; face++)
        {
            faceProps.SetColor(BaseColor, faceColors[face]);
            renderer.SetPropertyBlock(faceProps, face);
        }
    }

    private void AddNumber(int number, Vector3 left, Vector3 right, Vector3 tip)
    {
        Vector3 normal = Vector3.Cross(tip - left, right - left).normalized;
        Vector3 center = Vector3.Lerp((left + right) * 0.5f, tip, 0.36f);

        var text = new GameObject(number.ToString()).AddComponent<TextMeshPro>();
        text.transform.SetParent(pyramid.transform, false);
        text.transform.localPosition = center + normal * 1.5f;
        text.transform.localRotation = Quaternion.LookRotation(-normal, Vector3.up);
        text.transform.localScale = Vector3.one * 12f;
        text.rectTransform.sizeDelta = new Vector2(12f, 10f);
        text.font = numberFont;
        text.text = number.ToString();
        text.fontSize = 65f;
        text.alignment = TextAlignmentOptions.Center;
        text.color = numberColor;
    }

    private void OnDestroy()
    {
        if (pyramidMesh != null)
            Destroy(pyramidMesh);
    }
}
