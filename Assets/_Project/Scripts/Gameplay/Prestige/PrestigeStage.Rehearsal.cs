using System;
using System.Collections.Generic;
using GranVia.Gameplay.Upgrades.Tree;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El ensayo de la página, que dirige <see cref="PrestigeBackstage"/>: la tarjeta gráfica tiene que traducir cada clase de dibujo la primera vez que la
    /// ve, parándolo todo. Aquí se le enseñan antes de abrir el menú.
    /// </summary>
    internal sealed partial class PrestigeStage
    {
        private RenderTexture _tiny, _tinySoft;
        private GraphicsStateCollection _states;

        /// <summary>
        /// Manda a la tarjeta gráfica que vaya traduciendo en otros hilos la pasada de las armas, con esas mallas. Lo hace sola la primera vez que ve
        /// cada clase de malla, pero de golpe y parándolo todo.
        /// </summary>
        public void Translate(IEnumerable<Mesh> meshes)
        {
            MakeTiny();
            if (!SystemInfo.supportsParallelPSOCreation)
            {
                return;
            }

            _states = new GraphicsStateCollection
            {
                name = "Página de prestigio",
                graphicsDeviceType = SystemInfo.graphicsDeviceType,
                runtimePlatform = Application.platform,
                qualityLevelName = QualitySettings.names[QualitySettings.GetQualityLevel()],
            };
            var pass = new PassIdentifier(0, (uint)Pass.Weapon);
            var state = new GraphicsStateCollection.GraphicsState { topology = MeshTopology.Triangles };
            state.SetRenderStateData(_material.shader, pass);
            using var image = new NativeArray<AttachmentDescriptor>(new[] { new AttachmentDescriptor(Format), new AttachmentDescriptor(_tiny.depthStencilFormat) }, Allocator.Temp);
            using var output = new NativeArray<SubPassDescriptor>(new[] { new SubPassDescriptor { inputs = AttachmentIndexArray.Emtpy, colorOutputs = new AttachmentIndexArray(new[] { 0 }) } }, Allocator.Temp);
            state.SetRenderPassData(Samples, image, output, 0, 1);
            var kinds = new HashSet<(int, bool, bool, bool)>();
            foreach (Mesh mesh in meshes) // Solo una de cada clase, según lo que lleva cada vértice: las armas suman cientos.
            {
                if (mesh != null && kinds.Add((mesh.vertexAttributeCount, mesh.HasVertexAttribute(VertexAttribute.Color), mesh.HasVertexAttribute(VertexAttribute.TexCoord0), mesh.HasVertexAttribute(VertexAttribute.Tangent))))
                {
                    state.SetMeshData(mesh, 0);
                    _states.AddGraphicsStateForVariant(_material.shader, pass, Array.Empty<LocalKeyword>(), state);
                }
            }

            _states.WarmUp();
        }

        /// <summary>Ya ha acabado <see cref="Translate"/>, o con esta gráfica no se puede hacer aparte.</summary>
        public bool Translated => _tiny != null && (_states == null || _states.isWarmedUp);

        /// <summary>Lo que pinte <paramref name="draw"/>, en una imagen diminuta que nadie ve: la primera vez siempre cuesta algo.</summary>
        public void Rehearse(Action draw)
        {
            MakeTiny();
            Aim(_tiny);
            draw();
            Finish(_tiny, _tinySoft);
        }

        private void MakeTiny()
        {
            if (_tiny == null)
            {
                _tiny = Create(16, 16, "Ensayo de la página de prestigio");
                _tinySoft = CreateSoft(_tiny);
            }
        }

        /// <summary>El de las pasadas a la pantalla, en el repintado de OnGUI: una en cada llamada, desde la 0. Cierto si no quedan más.</summary>
        public bool RehearseShow(int step)
        {
            var sheet = new Sheet { Center = new Vector2(-50f, -50f), Size = Vector2.one, Pixels = 1f };
            switch (step)
            {
                case 0:
                    DrawPage(sheet, Ink.Dry);
                    return false;
                case 1:
                    DrawWeapon(sheet, Ink.Dry, UpgradeGlyph.Skull);
                    return false;
                default:
                    DrawSlash(sheet, Ink.Dry, 0f, 1f, 0f, 1f);
                    return true;
            }
        }

        private void EndRehearsals()
        {
            Drop(ref _tiny);
            Drop(ref _tinySoft);
            Object.Destroy(_states);
        }
    }
}
