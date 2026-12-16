using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace GranVia.Gameplay.Upgrades.Tree
{
    /// <summary>
    /// Con el árbol abierto, la calle de detrás se desenfoca, se oscurece y pierde color (un volumen
    /// de postprocesado propio, por encima del de <see cref="CityAtmosphere"/>). Su peso sigue a la
    /// apertura del menú, así que entra y sale suave.
    /// </summary>
    internal sealed class TreeBackdrop
    {
        private readonly Volume _volume;
        private readonly VolumeProfile _profile;

        public TreeBackdrop(GameObject host)
        {
            _profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _profile.name = "Árbol de la Muerte";

            DepthOfField blur = _profile.Add<DepthOfField>();
            blur.mode.Override(DepthOfFieldMode.Gaussian);
            blur.gaussianStart.Override(0f);
            blur.gaussianEnd.Override(1.5f);
            blur.gaussianMaxRadius.Override(1.5f);
            blur.highQualitySampling.Override(true);

            ColorAdjustments color = _profile.Add<ColorAdjustments>();
            color.postExposure.Override(-0.9f);
            color.saturation.Override(-55f);
            color.contrast.Override(-8f);

            Vignette vignette = _profile.Add<Vignette>();
            vignette.intensity.Override(0.42f);
            vignette.smoothness.Override(0.55f);
            vignette.color.Override(Color.black);

            _volume = host.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = 80f;
            _volume.weight = 0f;
            _volume.sharedProfile = _profile;
            _volume.enabled = false;
        }

        public void SetAmount(float amount)
        {
            _volume.weight = amount;
            _volume.enabled = amount > 0.001f;
        }

        public void Dispose()
        {
            if (_profile != null)
            {
                Object.Destroy(_profile);
            }
        }
    }
}
