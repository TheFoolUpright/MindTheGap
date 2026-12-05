using UnityEngine;
using UnityEngine.Rendering.Universal;

public sealed class MetroTunnelFogRendererFeature : FullScreenPassRendererFeature
{
    private Material fogMaterial;

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        MetroTunnelFog fog = MetroTunnelFog.Active;
        Camera camera = renderingData.cameraData.camera;
        if (fog == null || passMaterial == null || camera.cameraType == CameraType.Preview ||
            camera.cameraType == CameraType.Reflection || renderingData.cameraData.renderType == CameraRenderType.Overlay)
            return;

        if (fogMaterial == null)
            fogMaterial = new Material(passMaterial) { hideFlags = HideFlags.HideAndDontSave };

        if (!fog.ApplyTo(fogMaterial, camera))
            return;

        Material template = passMaterial;
        passMaterial = fogMaterial;
        base.AddRenderPasses(renderer, ref renderingData);
        passMaterial = template;
    }

    protected override void Dispose(bool disposing)
    {
        UnityEngine.Rendering.CoreUtils.Destroy(fogMaterial);
        fogMaterial = null;
        base.Dispose(disposing);
    }
}
