using UnityEditor;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Importa las armas con manos animadas (Resources/Arsenal/&lt;Arma&gt;/&lt;Arma&gt;ToonAnim.fbx, de
    /// Tools/Blender/exportar_animaciones_pistola.py): animación genérica sin comprimir ni reducir claves (GunRig la
    /// muestrea fotograma a fotograma, y la corredera y los dedos se notan si se mueven), una sola toma sin bucle.
    /// </summary>
    internal sealed class ArmaAnimadaImporter : AssetPostprocessor
    {
        public override uint GetVersion() => 1;

        private void OnPreprocessModel()
        {
            if (!assetPath.Contains("/Resources/Arsenal/") || !assetPath.EndsWith("ToonAnim.fbx", System.StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var importer = (ModelImporter)assetImporter;
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
            importer.importAnimation = true;
            importer.animationCompression = ModelImporterAnimationCompression.Off;
            importer.resampleCurves = true;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.importConstraints = false;
            importer.addCollider = false;
            importer.isReadable = false;
            importer.importTangents = ModelImporterTangents.None;
        }
    }
}
