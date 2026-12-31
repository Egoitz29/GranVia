using GranVia.Crowd;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>
    /// El lanzagranadas (arma de prueba, tecla 8; no está en el árbol de mejoras). Cada clic lanza una granada que vuela
    /// en arco hacia la mira y estalla al tocar algo (<see cref="LauncherShell"/>) con la explosión de la granada de
    /// mano (<see cref="Arsenal.Blast"/>, con sus mejoras de radio). Al disparar: fogonazo, humo, retroceso fuerte y el
    /// tambor gira a la recámara siguiente. Seis recámaras; R o el tambor vacío recargan granada a granada (si se
    /// interrumpe, se quedan las que ya entraron). La maneja <see cref="Arsenal"/>; cómo se ve lo lleva
    /// <see cref="LauncherRig"/>; los números, <see cref="LauncherMotion"/>.
    /// </summary>
    internal sealed class GrenadeLauncher
    {
        /// <summary>Plomo maldito: radio de las granadas hijas respecto a la que las suelta, entre estos metros.</summary>
        private const float ScatterShare = 0.65f;
        private const float ScatterMinRadius = 2.6f;
        private const float ScatterMaxRadius = 3.4f;

        private readonly Arsenal _arsenal;
        private readonly FirstPersonPlayer _player;
        private Material _shellMaterial;
        private float _nextShot;
        private bool _held;
        private float _asked; // Hasta cuándo vale el último clic (ver Arsenal.ClickMemory).

        public GrenadeLauncher(Arsenal arsenal, FirstPersonPlayer player)
        {
            _arsenal = arsenal;
            _player = player;
        }

        private int _fired;

        /// <summary>«La séptima trompeta»: la próxima granada abre un agujero negro.</summary>
        internal bool TrumpetNext => Prestige.Has(PrestigeSkill.Trumpet) && (_fired + 1) % Mathf.Max(1, Mathf.RoundToInt(Prestige.Values.TrumpetEvery)) == 0;

        public int Ammo { get; private set; } = -1;

        public int Magazine => _arsenal.Scaled(_arsenal.View.Launcher.Motion.magazine);

        /// <param name="inHand">Es el arma elegida y se puede jugar (sin menús ni cinemáticas).</param>
        /// <param name="trigger">Clic apretado.</param>
        /// <param name="reload">R pulsada este fotograma.</param>
        public void Tick(bool inHand, bool trigger, bool reload)
        {
            WeaponView view = _arsenal.View;
            LauncherRig rig = view.Launcher;
            LauncherMotion m = rig.Motion;
            if (Ammo < 0)
            {
                Ammo = Magazine;
            }

            Ammo = Mathf.Min(Ammo, Magazine);
            bool press = trigger && !_held;
            _held = trigger;
            _asked = !inHand ? 0f : press ? Time.time + Arsenal.ClickMemory : _asked;
            bool asked = Time.time < _asked;
            rig.Trigger = inHand && trigger;
            rig.DrumClick ??= _arsenal.Sounds.CylinderClick;
            rig.Closed ??= _arsenal.Sounds.MagazineIn;
            rig.Emptied ??= DropCasing;
            bool ready = inHand && view.CanAct;
            if (!ready)
            {
                return;
            }

            if (reload && (Ammo < Magazine || _arsenal.InfiniteAmmo)) // Con munición sin fin (laboratorio), R recarga igual: para verlo.
            {
                StartReload(rig);
                return;
            }

            if (asked && Ammo <= 0)
            {
                _asked = 0f;
                _arsenal.Sounds.Empty();
                StartReload(rig);
                return;
            }

            if (asked && Ammo > 0 && Time.time >= _nextShot)
            {
                _asked = 0f;
                _nextShot = Time.time + m.interval;
                Fire(view, rig, m);
            }
            else if (Ammo <= 0 && Time.time >= _nextShot)
            {
                StartReload(rig);
            }
        }

        private void StartReload(LauncherRig rig)
        {
            if (rig.IsReloading)
            {
                return;
            }

            LauncherMotion m = rig.Motion;
            int missing = _arsenal.InfiniteAmmo ? Magazine : Magazine - Ammo;
            if (missing <= 0)
            {
                return;
            }

            float share = 0.35f + 0.65f * missing / Magazine; // Meter una sola granada tarda menos que llenarlo.
            int shells = Mathf.Min(missing, LauncherRig.Chambers); // Con el cargador ampliado caben más que recámaras: cada una que se mete cuenta por varias.
            int before = Ammo, loaded = 0;
            rig.Reload(m.reloadTime * share * _arsenal.ReloadScale, shells, () =>
            {
                loaded++;
                Ammo = Mathf.Min(before + Mathf.CeilToInt((float)missing * loaded / shells), Magazine);
                _arsenal.Sounds.CylinderClick();
            });
        }

        /// <summary>Un casquillo resbala por detrás del tambor, con la boca del arma hacia arriba.</summary>
        private void DropCasing(Vector3 position)
        {
            Transform eye = _arsenal.View.Eye;
            _arsenal.Effects.HeavyCasing(position, eye.up * -Random.Range(0.5f, 0.9f) - eye.forward * Random.Range(0.35f, 0.6f) + Random.insideUnitSphere * 0.2f);
        }

        private void Fire(WeaponView view, LauncherRig rig, LauncherMotion m)
        {
            if (!_arsenal.InfiniteAmmo)
            {
                Ammo--;
            }

            Transform eye = view.Eye;

            // Sale de delante del arma hacia donde apunta la mira (lo primero que hay en el centro de la pantalla).
            Vector3 start = eye.TransformPoint(new Vector3(0.14f, -0.08f, 0.75f));
            Vector3 aim = CrowdRagdollSystem.RaycastSolid(new Ray(eye.position, eye.forward), out RaycastHit target, 150f)
                ? target.point
                : eye.position + eye.forward * 150f;
            if (Physics.Linecast(eye.position, start, out RaycastHit wall, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                start = wall.point + wall.normal * 0.08f; // Pegado a una pared no la atraviesa: estalla ahí mismo.
            }

            Vector3 direction = (aim - start).sqrMagnitude > 1f ? (aim - start).normalized : eye.forward;
            Vector3 velocity = direction * m.shellSpeed + _player.GetComponent<CharacterController>().velocity * 0.3f;
            GameObject shell = MakeShell(start);
            bool trumpet = TrumpetNext;
            _fired++;
            if (trumpet)
            {
                shell.transform.localScale = Vector3.one * 2.4f;
                _arsenal.Sounds.PlagueShot();
            }

            shell.AddComponent<LauncherShell>().Launch(velocity, m.shellGravity, m.shellFuse, _player.transform, _arsenal.Effects,
                (point, grounded) =>
                {
                    if (BlackHole.Feed(point))
                    {
                        return; // Se la ha tragado: reventará más grande.
                    }

                    if (trumpet)
                    {
                        BlackHole.Open(_arsenal, point);
                        return;
                    }

                    if (Prestige.Has(PrestigeSkill.Traca) && PrestigeRunner.Instance != null)
                    {
                        PrestigeRunner.Instance.Traca.Begin(_arsenal, point, direction);
                        return;
                    }

                    if (Prestige.Has(PrestigeSkill.Tag) && PrestigeRunner.Instance != null && PrestigeRunner.Instance.Tag.Begin(_arsenal, point))
                    {
                        return;
                    }

                    _arsenal.Blast(point, _arsenal.BlastRadius * m.blastScale, m.blastImpulse, grounded, loudness: m.blastLoudness);
                    Scatter(point);
                });

            // Lo que tienen todas al disparar: fogonazo con su luz, humo, retroceso del arma y de la cámara, y el ruido.
            Vector3 muzzle = rig.Muzzle;
            _arsenal.Effects.Muzzle(muzzle, eye.forward, m.flashSize, eye);
            for (int i = 0; i < 4; i++)
            {
                _arsenal.Effects.Exhaust(muzzle + eye.forward * 0.05f, eye.forward, 0.6f);
            }

            view.Kick(m.modelKick);
            _player.AddRecoil(m.cameraKick, Random.Range(-0.4f, 0.4f) * m.cameraKick);
            _player.AddShake(m.shake);
            _arsenal.Sounds.Launch();
            CrowdCommands.Scare(eye.position, m.scareRadius);
            rig.Fired();
        }

        /// <summary>
        /// Plomo maldito: de la explosión saltan una granada más pequeña por nivel, repartidas alrededor. También con la
        /// granada de mano. Esas ya no sueltan más.
        /// </summary>
        internal void Scatter(Vector3 point)
        {
            int count = _arsenal.CursedLevel;
            float radius = Mathf.Clamp(_arsenal.BlastRadius * ScatterShare, ScatterMinRadius, ScatterMaxRadius);
            LauncherMotion m = _arsenal.View.Launcher.Motion;
            float turn = Random.Range(0f, 360f);
            for (int i = 0; i < count; i++)
            {
                Vector3 outward = Quaternion.AngleAxis(turn + 360f * i / count, Vector3.up) * Vector3.forward;
                Vector3 velocity = outward * Random.Range(5f, 6.5f) + Vector3.up * Random.Range(4.5f, 5.5f);
                MakeShell(point + Vector3.up * 0.4f).AddComponent<LauncherShell>().Launch(velocity, 1f, 3f, _player.transform, _arsenal.Effects,
                    (at, grounded) => _arsenal.Blast(at, radius, m.blastImpulse * 0.8f, grounded, loudness: m.blastLoudness * 0.8f), unarmed: 0.35f);
            }
        }

        /// <summary>La granada de 40 mm: un cilindro de latón con la punta redonda, mirando hacia delante.</summary>
        private GameObject MakeShell(Vector3 position)
        {
            if (_shellMaterial == null)
            {
                _shellMaterial = WeaponSurface.Create("Brass");
            }

            var shell = new GameObject("Granada del lanzagranadas");
            shell.transform.position = position;
            var body = new GameObject("Vaina");
            body.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Capsule.fbx");
            body.transform.SetParent(shell.transform, false);
            body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            body.transform.localScale = new Vector3(0.045f, 0.035f, 0.045f);
            var renderer = body.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _shellMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return shell;
        }
    }
}
