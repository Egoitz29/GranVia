using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.RenderGraphModule.Util;
using UnityEngine.Rendering.Universal;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Dibuja los brazos y las armas encima de la imagen ya acabada de la cámara principal, vistos por su propia cámara
    /// (la de <see cref="DeathArmView"/>, que está apagada y solo pone el ojo): con su capa, sus planos de corte y la
    /// profundidad a cero, para que no se metan en las paredes ni en la gente.
    ///
    /// Eran una segunda cámara en la pila de URP. Se veía igual, pero para saber qué ve otra cámara Unity espera a que nadie
    /// esté dibujando a la multitud, y el hilo principal se quedaba parado hasta que acababa de dibujarse la primera: de 0,6 a
    /// 1 ms por fotograma, más lo que cuesta preparar otra cámara entera. Aquí se mira antes de empezar la principal
    /// (<see cref="Enqueue"/>), cuando no hay nada que esperar.
    ///
    /// Las luces son las que la cámara principal ha repartido por la pantalla, así que solo vale con Forward+.
    /// </summary>
    internal sealed class ArmsPass : ScriptableRenderPass
    {
        /// <summary>Las pasadas de los shaders que URP dibuja en una cámara.</summary>
        private static readonly List<ShaderTagId> ShaderTags = new List<ShaderTagId>
        {
            new ShaderTagId("SRPDefaultUnlit"),
            new ShaderTagId("UniversalForward"),
            new ShaderTagId("UniversalForwardOnly"),
        };

        /// <summary>Fuerza 0: ni los edificios ni la gente les dan sombra.</summary>
        private static readonly Vector4 NoShadow = new Vector4(0f, 0f, 1f, 0f);

        private readonly Camera _eye;
        private CullingResults _seen;

        public ArmsPass(Camera eye)
        {
            _eye = eye;
            profilingSampler = new ProfilingSampler("Brazos");
            renderPassEvent = RenderPassEvent.AfterRenderingPostProcessing; // Ni el brillo ni los colores de la calle los tocan.
            requiresIntermediateTexture = true;
        }

        /// <summary>Mira qué brazos y armas se ven y se apunta para dibujarlos en <paramref name="camera"/>. Al empezar esa cámara.</summary>
        public void Enqueue(ScriptableRenderContext context, Camera camera)
        {
            if (!_eye.TryGetCullingParameters(out ScriptableCullingParameters parameters))
            {
                return;
            }

            parameters.cullingOptions &= ~CullingOptions.ShadowCasters;
            _seen = context.Cull(ref parameters);
            camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(this);
        }

        public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
        {
            var targets = frame.Get<UniversalResourceData>();
            var camera = frame.Get<UniversalCameraData>();
            var rendering = frame.Get<UniversalRenderingData>();
            var lights = frame.Get<UniversalLightData>();

            RendererListHandle List(RenderQueueRange queue, SortingCriteria sorting) => graph.CreateRendererList(new RendererListParams(
                _seen, RenderingUtils.CreateDrawingSettings(ShaderTags, rendering, camera, lights, sorting), new FilteringSettings(queue)));

            TextureHandle color = WithSamplesOf(targets.activeDepthTexture, graph, targets);
            using (IRasterRenderGraphBuilder builder = graph.AddRasterRenderPass(passName, out PassData data, profilingSampler))
            {
                Matrix4x4 projection = _eye.projectionMatrix;
                if (_eye.pixelRect != camera.camera.pixelRect)
                {
                    projection.m00 *= _eye.aspect / camera.camera.aspect; // La principal dibuja en una imagen con otra forma.
                }

                data.Eye = new Lens(_eye, _eye.worldToCameraMatrix, projection);
                data.Main = new Lens(camera.camera, camera.GetViewMatrix(), camera.GetProjectionMatrix());
                data.Color = color;
                data.Msaa = camera.cameraTargetDescriptor.msaaSamples > 1;
                data.Opaque = List(RenderQueueRange.opaque, camera.defaultOpaqueSortFlags);
                data.Transparent = List(RenderQueueRange.transparent, SortingCriteria.CommonTransparent);

                builder.SetRenderAttachment(data.Color, 0);
                builder.SetRenderAttachmentDepth(targets.activeDepthTexture);
                builder.UseRendererList(data.Opaque);
                builder.UseRendererList(data.Transparent);
                builder.UseAllGlobalTextures(true);
                builder.AllowGlobalStateModification(true);
                builder.SetRenderFunc(static (PassData pass, RasterGraphContext context) => Draw(pass, context));
            }
        }

        /// <summary>
        /// La imagen de la cámara, con las mismas muestras por píxel que <paramref name="depth"/>. Ya las tiene, salvo cuando se
        /// desenfoca la calle (al abrir y cerrar el árbol): entonces sale del postprocesado sin ellas, y los brazos necesitan sus
        /// bordes suavizados igual que siempre. Se pasa a otra que sí las tiene.
        /// </summary>
        private static TextureHandle WithSamplesOf(TextureHandle depth, RenderGraph graph, UniversalResourceData targets)
        {
            TextureHandle color = targets.activeColorTexture;
            RenderTargetInfo image = graph.GetRenderTargetInfo(color);
            int samples = graph.GetRenderTargetInfo(depth).msaaSamples;
            if (image.msaaSamples == samples)
            {
                return color;
            }

            TextureHandle smooth = graph.CreateTexture(new TextureDesc(image.width, image.height)
            {
                name = "_CameraColorBehindArms",
                format = image.format,
                msaaSamples = (MSAASamples)samples,
            });
            graph.AddBlitPass(color, smooth, Vector2.one, Vector2.zero, filterMode: RenderGraphUtils.BlitFilterMode.ClampNearest, passName: "Imagen tras los brazos");
            targets.cameraColor = smooth;
            return smooth;
        }

        private static void Draw(PassData data, RasterGraphContext context)
        {
            RasterCommandBuffer cmd = context.cmd;
            bool flipped = context.GetTextureUVOrigin(data.Color) == TextureUVOrigin.BottomLeft;
            cmd.ClearRenderTarget(true, false, Color.clear);
            data.Eye.Apply(cmd, flipped);
            cmd.SetGlobalVector(Ids.ShadowParams, NoShadow);

            cmd.SetGlobalVector(Ids.DrawObjectPassData, new Vector4(0f, 0f, 0f, 1f));
            cmd.SetGlobalFloat(Ids.AlphaToMaskAvailable, data.Msaa ? 1f : 0f);
            cmd.DrawRendererList(data.Opaque);

            cmd.SetGlobalVector(Ids.DrawObjectPassData, Vector4.zero);
            cmd.SetGlobalFloat(Ids.AlphaToMaskAvailable, 0f);
            cmd.DrawRendererList(data.Transparent);
            data.Main.Apply(cmd, flipped);
        }

        private sealed class PassData
        {
            public Lens Eye, Main;
            public TextureHandle Color;
            public RendererListHandle Opaque, Transparent;
            public bool Msaa;
        }

        /// <summary>Lo que los shaders saben de la cámara y cambia de la principal a la de los brazos.</summary>
        private readonly struct Lens
        {
            private readonly Matrix4x4 _view;
            private readonly Matrix4x4 _projection;
            private readonly Vector4 _position;
            private readonly float _near;
            private readonly float _far;

            public Lens(Camera camera, Matrix4x4 view, Matrix4x4 projection)
            {
                _view = view;
                _projection = projection;
                _position = camera.transform.position;
                _near = camera.nearClipPlane;
                _far = camera.farClipPlane;
            }

            public void Apply(RasterCommandBuffer cmd, bool flipped)
            {
                Matrix4x4 inverseView = _view.inverse;
                Matrix4x4 inverseProjection = GL.GetGPUProjectionMatrix(_projection, flipped).inverse;
                float ratio = _far / _near;
                cmd.SetViewProjectionMatrices(_view, _projection);
                cmd.SetGlobalMatrix(Ids.InverseView, inverseView);
                cmd.SetGlobalMatrix(Ids.InverseProjection, inverseProjection);
                cmd.SetGlobalMatrix(Ids.InverseViewProjection, inverseView * inverseProjection);
                cmd.SetGlobalVector(Ids.CameraPosition, _position);
                cmd.SetGlobalVector(Ids.ProjectionParams, new Vector4(flipped ? -1f : 1f, _near, _far, 1f / _far));
                cmd.SetGlobalVector(Ids.ZBufferParams, SystemInfo.usesReversedZBuffer
                    ? new Vector4(ratio - 1f, 1f, (ratio - 1f) / _far, 1f / _far)
                    : new Vector4(1f - ratio, ratio, (1f - ratio) / _far, ratio / _far));
            }
        }

        private static class Ids
        {
            public static readonly int InverseView = Shader.PropertyToID("unity_MatrixInvV");
            public static readonly int InverseProjection = Shader.PropertyToID("unity_MatrixInvP");
            public static readonly int InverseViewProjection = Shader.PropertyToID("unity_MatrixInvVP");
            public static readonly int CameraPosition = Shader.PropertyToID("_WorldSpaceCameraPos");
            public static readonly int ProjectionParams = Shader.PropertyToID("_ProjectionParams");
            public static readonly int ZBufferParams = Shader.PropertyToID("_ZBufferParams");
            public static readonly int ShadowParams = Shader.PropertyToID("_MainLightShadowParams");
            public static readonly int DrawObjectPassData = Shader.PropertyToID("_DrawObjectPassData");
            public static readonly int AlphaToMaskAvailable = Shader.PropertyToID("_AlphaToMaskAvailable");
        }
    }
}
