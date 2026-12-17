using System.Collections.Generic;
using Unity.Entities;
using UnityEngine;

namespace GranVia.Core
{
    /// <summary>
    /// Contrato entre el entorno (calles, plazas, rampas...) y cualquier simulación que
    /// se mueva por él. La multitud solo conoce esta interfaz, de modo que el entorno
    /// procedural actual puede sustituirse por calles reales importadas sin tocar la simulación.
    /// </summary>
    public interface IWalkableSurfaceProvider
    {
        /// <summary>Rectángulo transitable en el plano XZ del mundo (x = X, y = Z).</summary>
        Rect WalkableBounds { get; }

        /// <summary>
        /// Genera la rejilla de alturas del área transitable. El llamador es dueño del
        /// BlobAsset devuelto y debe liberarlo con Dispose() cuando ya no se use.
        /// </summary>
        BlobAssetReference<WalkableHeightField> BuildHeightField();

        /// <summary>Sitios que la gente puede usar (bancos, terrazas, escaparates...). Vacío si no hay.</summary>
        IReadOnlyList<StreetPlace> Places { get; }
    }
}
