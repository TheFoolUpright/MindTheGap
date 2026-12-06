using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

public sealed class ExplorerTransitionRendererFeature : FullScreenPassRendererFeature
{
    private SnapshotPass snapshotPass;

    public override void Create()
    {
        base.Create();
        snapshotPass?.Release();
        snapshotPass = new SnapshotPass
        {
            renderPassEvent = (RenderPassEvent)injectionPoint,
            requiresIntermediateTexture = true
        };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        ExplorerTransitionPresentation presentation = ExplorerTransitionPresentation.Active;
        if (presentation == null)
            return;

        Material material = presentation.MaterialFor(renderingData.cameraData.camera);
        if (material == null)
            return;

        if (presentation.UsesSnapshot)
        {
            snapshotPass.Setup(material, presentation.SnapshotVersion);
            renderer.EnqueuePass(snapshotPass);
            return;
        }

        fetchColorBuffer = false;
        passIndex = 0;
        passMaterial = material;
        base.AddRenderPasses(renderer, ref renderingData);
        passMaterial = null;
    }

    protected override void Dispose(bool disposing)
    {
        snapshotPass?.Release();
        base.Dispose(disposing);
    }

    private sealed class SnapshotPass : ScriptableRenderPass
    {
        private sealed class CapturedView
        {
            public RTHandle texture;
            public Material material;
            public int version;
        }

        private readonly Dictionary<int, CapturedView> capturedViews = new();
        private Material material;
        private int version;

        internal void Setup(Material transitionMaterial, int snapshotVersion)
        {
            material = transitionMaterial;
            version = snapshotVersion;
        }

        internal void Release()
        {
            foreach (CapturedView view in capturedViews.Values)
                view.texture?.Release();
            capturedViews.Clear();
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resources = frameData.Get<UniversalResourceData>();
            var camera = frameData.Get<UniversalCameraData>();
            TextureHandle color = resources.activeColorTexture;
            if (!color.IsValid())
                return;

            // Single-pass XR stores both eyes in the same texture array.
            int viewIndex = camera.xr.enabled ? camera.xr.multipassId : 0;
            if (!capturedViews.TryGetValue(viewIndex, out CapturedView view))
            {
                view = new CapturedView();
                capturedViews.Add(viewIndex, view);
            }

            var descriptor = camera.cameraTargetDescriptor;
            descriptor.depthBufferBits = 0;
            descriptor.msaaSamples = 1;
            descriptor.bindMS = false;
            descriptor.memoryless = RenderTextureMemoryless.None;
            bool resized = RenderingUtils.ReAllocateHandleIfNeeded(
                ref view.texture, descriptor, FilterMode.Bilinear, TextureWrapMode.Clamp,
                name: "_ExplorerTransitionSnapshot");
            TextureHandle frozenView = renderGraph.ImportTexture(view.texture);

            if (resized || material != view.material || version != view.version)
            {
                renderGraph.AddBlitPass(color, frozenView, Vector2.one, Vector2.zero,
                    passName: "Capture Explorer Transition Frame");
                view.material = material;
                view.version = version;
            }

            var distortion = new RenderGraphUtils.BlitMaterialParameters(frozenView, color, material, 1);
            renderGraph.AddBlitPass(distortion, passName: "Distort Frozen Explorer Frame");
        }
    }
}
