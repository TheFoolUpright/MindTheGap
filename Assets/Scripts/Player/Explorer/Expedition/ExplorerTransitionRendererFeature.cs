using UnityEngine.Rendering.Universal;

// Only the brief distortion needs to read a copy of the camera image.
public sealed class ExplorerTransitionRendererFeature : FullScreenPassRendererFeature
{
    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        ExplorerTransitionPresentation presentation = ExplorerTransitionPresentation.Active;
        if (presentation == null)
            return;

        passMaterial = presentation.MaterialFor(renderingData.cameraData.camera);
        if (passMaterial != null)
        {
            fetchColorBuffer = presentation.IsDistortingView;
            passIndex = fetchColorBuffer ? 1 : 0;
            base.AddRenderPasses(renderer, ref renderingData);
        }
        passMaterial = null;
    }
}
