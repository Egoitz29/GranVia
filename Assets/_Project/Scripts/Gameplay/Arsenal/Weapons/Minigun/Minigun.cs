using GranVia.Crowd;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// La minigun (arma de prueba, tecla 7; no está en el árbol de mejoras). Con el clic mantenido los cañones cogen
    /// velocidad y, en cuanto giran algo (<see cref="MinigunMotion.fireSpin"/>), empieza a escupir balas cada vez más
    /// deprisa hasta el triple largo que la metralleta (las mismas balas, ver <see cref="Arsenal.ShootBullet"/>, más
    /// fuertes y atravesando a uno más): cuanto más larga la ráfaga, más se abren. Disparando frena al jugador. Al
    /// soltar, los cañones siguen girando un rato: volver a apretar enseguida dispara antes. Una caja de
    /// <see cref="MinigunMotion.magazine"/> balas; R o la caja vacía la cambian. La maneja <see cref="Arsenal"/>; cómo se
    /// ve lo lleva <see cref="MinigunRig"/>; los números, <see cref="MinigunMotion"/>.
    /// </summary>
    internal sealed class Minigun
    {
        private readonly Arsenal _arsenal;
        private readonly FirstPersonPlayer _player;
        private readonly MinigunSound _sound;
        private float _spin;
        private float _firing;
        private float _burst;
        private float _nextShot;
        private float _nextScare;
        private int _shotCount;
        private readonly AmenBeam _beam;
        private float _nextBeamAmmo;

        public Minigun(Arsenal arsenal, FirstPersonPlayer player)
        {
            _arsenal = arsenal;
            _player = player;
            _sound = new MinigunSound(arsenal.gameObject);
            _beam = new AmenBeam(arsenal);
        }

        /// <summary>«Amén»: lo calientes que están los cañones; con 1, las balas son un rayo. Sin la habilidad, 0.</summary>
        internal float AmenHeat { get; private set; }

        /// <summary>Echando balas (o el rayo) este fotograma.</summary>
        internal bool Shooting { get; private set; }

        private const float BeamAmmoPerSecond = 20f;

        public int Ammo { get; private set; } = -1;

        public int Magazine => _arsenal.Scaled(Motion.magazine);

        /// <summary>Desvío actual de las balas (grados): la mira se abre con él.</summary>
        public float Spread { get; private set; }

        private MinigunMotion Motion => _arsenal.View.Minigun.Motion;

        /// <param name="inHand">Es el arma elegida y se puede jugar (sin menús ni cinemáticas).</param>
        /// <param name="trigger">Clic apretado.</param>
        /// <param name="reload">R pulsada este fotograma.</param>
        public void Tick(bool inHand, bool trigger, bool reload, float deltaTime)
        {
            WeaponView view = _arsenal.View;
            MinigunRig rig = view.Minigun;
            MinigunMotion m = rig.Motion;
            rig.Touched ??= _arsenal.Sounds.CylinderClick;
            rig.Slapped ??= _arsenal.Sounds.Slap;
            if (Ammo < 0)
            {
                Ammo = Magazine;
            }

            bool ready = inHand && view.CanAct;
            if (ready && reload && (Ammo < Magazine || _arsenal.InfiniteAmmo)) // Con balas sin fin (laboratorio), R la cambia igual: para verlo.
            {
                StartReload(rig);
                ready = false;
            }

            if (ready && trigger && Ammo <= 0) // También si ya se apretaba al sacarla: si no, giraba vacía sin recargar.
            {
                _arsenal.Sounds.Empty();
                StartReload(rig);
                ready = false;
            }

            bool spinning = ready && trigger;
            if (spinning)
            {
                rig.Cancel(); // Lo que le quede de asentarse, de sacarla o de recargarla.
            }

            _spin = Mathf.MoveTowards(_spin, spinning ? 1f : 0f, deltaTime / (spinning ? m.spinUp : inHand ? m.spinDown : 0.3f));
            bool firing = spinning && _spin >= m.fireSpin && Ammo > 0;
            Shooting = firing;
            bool amen = Prestige.Has(PrestigeSkill.Amen);
            _burst = firing ? _burst + deltaTime : amen ? 0f : Mathf.MoveTowards(_burst, 0f, deltaTime * 3f);
            float heat = amen ? Mathf.Clamp01(_burst / Mathf.Max(0.1f, Prestige.Values.AmenWarm)) : 0f;
            AmenHeat = heat >= AmenHeat ? heat : Mathf.MoveTowards(AmenHeat, heat, deltaTime * 1.5f); // Al soltar se enfrían poco a poco, pero hay que empezar de nuevo.
            bool beam = firing && heat >= 1f;
            _firing = Mathf.MoveTowards(_firing, firing ? 1f : 0f, deltaTime * 12f);
            Spread = Mathf.Lerp(m.spreadMin, m.spreadMax, Mathf.Clamp01(_burst / m.spreadTime));

            if (beam)
            {
                _beam.Fire(view.Eye, rig.Muzzle);
                _nextShot = Time.time;
                if (!_arsenal.InfiniteAmmo && Time.time >= _nextBeamAmmo)
                {
                    _nextBeamAmmo = Time.time + 1f / BeamAmmoPerSecond;
                    Ammo--;
                }
            }
            else
            {
                _beam.Rest();
            }

            if (firing)
            {
                // Con pocos FPS no pierde cadencia: puede salir más de una bala por fotograma.
                // Al empezar dispara más despacio y acelera con los cañones.
                float speed = Mathf.Lerp(m.startRate, 1f, Mathf.InverseLerp(m.fireSpin, 1f, _spin));
                float interval = 1f / (m.fireRate * speed);
                _nextShot = Mathf.Max(_nextShot, Time.time - deltaTime);
                for (int shots = 0; !beam && Time.time >= _nextShot && Ammo > 0 && shots < 4; shots++)
                {
                    _nextShot += interval;
                    Fire(view, rig, m, shots == 0);
                }

                _player.HoldShake(0.22f);
                if (Time.time >= _nextScare)
                {
                    _nextScare = Time.time + 0.3f;
                    CrowdCommands.Scare(_player.transform.position, m.scareRadius);
                }

                if (Ammo <= 0)
                {
                    StartReload(rig);
                }
            }
            else
            {
                _nextShot = Time.time;
            }

            rig.Spin = _spin;
            rig.Firing = _firing;
            rig.Heat = AmenHeat;
            rig.Trigger = inHand && trigger;
            _player.Slowdown = Mathf.Max(_player.Slowdown, m.slowdown * (inHand ? Mathf.Max(_firing, _spin * 0.5f) : 0f));
            _sound.Tick(inHand, Mathf.Max(_spin, rig.DrawSpin), _firing, Time.unscaledDeltaTime);
        }

        private void StartReload(MinigunRig rig)
        {
            if (rig.IsReloading)
            {
                return;
            }

            rig.Reload(rig.Motion.reloadTime * _arsenal.ReloadScale, () =>
            {
                Ammo = Magazine;
                _arsenal.Sounds.MagazineIn();
            });
        }

        private void Fire(WeaponView view, MinigunRig rig, MinigunMotion m, bool withEffects)
        {
            if (!_arsenal.InfiniteAmmo)
            {
                Ammo--;
            }

            _shotCount++;
            Transform eye = view.Eye;
            Vector2 offset = Random.insideUnitCircle * Spread;
            Vector3 direction = eye.rotation * Quaternion.Euler(offset.y, offset.x, 0f) * Vector3.forward;
            var ray = new Ray(eye.position, direction);
            PrestigeRunner prestige = PrestigeRunner.Instance;
            if (prestige != null && Prestige.Has(PrestigeSkill.Saints))
            {
                prestige.Saints.Shoot(_arsenal, ray, m.range);
            }

            Vector3 end = _arsenal.ShootBullet(ray, m.range, m.impact, m.pierce);

            Vector3 muzzle = rig.Muzzle;
            if (_shotCount % 3 != 0)
            {
                _arsenal.Effects.Tracer(muzzle, end); // Dos de cada tres: con todas, una cortina.
            }

            if (prestige != null && Prestige.Has(PrestigeSkill.Rosary))
            {
                prestige.Rosary.Feed(rig.Ejector); // El casquillo no cae.
            }
            else
            {
                _arsenal.Effects.Casing(rig.Ejector, eye.right * 0.5f - eye.forward * 0.2f, -eye.up * 0.5f);
            }

            view.Kick(m.modelKick);
            _player.AddRecoil(m.cameraKick, Random.Range(-0.6f, 0.6f) * m.cameraKick);
            if (withEffects)
            {
                _arsenal.Effects.Muzzle(muzzle, eye.forward, m.flashSize, eye);
                _sound.Shot();
            }
        }
    }
}
