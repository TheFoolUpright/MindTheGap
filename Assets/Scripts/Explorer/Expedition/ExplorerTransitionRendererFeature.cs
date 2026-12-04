using UnityEngine.Rendering.Universal;

// Use URP's camera color copy and stereo-aware full-screen pass.
public sealed class ExplorerTransitionRendererFeature : FullScreenPassRendererFeature
{
    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        ExplorerTransitionPresentation presentation = ExplorerTransitionPresentation.Active;
        if (presentation == null)
            return;

        passMaterial = presentation.MaterialFor(renderingData.cameraData.camera);
        if (passMaterial != null)
            base.AddRenderPasses(renderer, ref renderingData);
        passMaterial = null;
    }
}
