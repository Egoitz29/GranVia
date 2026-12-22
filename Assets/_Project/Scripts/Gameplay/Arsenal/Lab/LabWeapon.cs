using System;
using System.Collections;
using GranVia.Crowd;
using GranVia.Gameplay.Upgrades.Tree;
using Unity.Entities;
using UnityEngine;

namespace GranVia.Gameplay.Lab
{
    /// <summary>
    /// Arma experimental del laboratorio (tecla 4, solo en la escena <see cref="Laboratorio"/>).
    ///
    /// Para probar una idea nueva basta con un archivo: una clase que herede de esta. <see cref="LabArsenal"/> la
    /// encuentra sola. Se rellena lo que haga falta:
    ///  - <see cref="Name"/>, <see cref="Glyph"/>, <see cref="Interval"/> (segundos entre usos) y <see cref="Hand"/>
    ///    (true = la mano desnuda; false = la pistola en la mano).
    ///  - <see cref="OnPress"/> (clic), <see cref="OnHold"/> (clic mantenido, cada <see cref="Interval"/>),
    ///    <see cref="OnRelease"/>, <see cref="OnAltPress"/> (clic derecho) y <see cref="Tick"/> (cada frame en la mano).
    ///  - <see cref="Settings"/>: deslizadores para el panel F1 (con <see cref="Slider"/>).
    /// Lo de abajo (apuntar, matar, efectos, lanzar, retroceso...) es la caja de herramientas.
    /// </summary>
    public abstract class LabWeapon
    {
        private LabArsenal _host;

        public abstract string Name { get; }

        /// <summary>Icono en la ficha del HUD.</summary>
        public virtual UpgradeGlyph Glyph => UpgradeGlyph.Skull;

        /// <summary>Segundos mínimos entre dos usos (clic o clic mantenido).</summary>
        public virtual float Interval => 0.4f;

        /// <summary>true = se ve la mano desnuda; false = la pistola.</summary>
        public virtual bool Hand => false;

        /// <summary>Lo que se ve en la mano ahora mismo (por defecto, según <see cref="Hand"/>: la mano desnuda o la pistola).</summary>
        public virtual WeaponId Shows => Hand ? WeaponId.None : WeaponId.Pistol;

        /// <summary>Una línea que explica qué hace (en el panel F1).</summary>
        public virtual string Description => string.Empty;

        /// <summary>Comprada en el árbol: sale en la ranura 4 también fuera del laboratorio.</summary>
        public virtual bool Owned => false;

        public virtual void OnPress() { }

        public virtual void OnHold() { }

        public virtual void OnRelease() { }

        public virtual void OnAltPress() { }

        public virtual void Tick() { }

        public virtual void Settings() { }

        internal void Bind(LabArsenal host) => _host = host;

        // ------------------------------------------------------------ Caja de herramientas: dónde y a quién

        protected Arsenal Arsenal => Arsenal.Instance;

        /// <summary>El ojo de la cámara.</summary>
        protected Transform Eye => Arsenal.View.Eye;

        /// <summary>El rayo del punto de mira.</summary>
        protected Ray AimRay => new Ray(Eye.position, Eye.forward);

        /// <summary>De dónde sale el disparo: la boca de la pistola o la punta del dedo.</summary>
        protected virtual Vector3 Muzzle
        {
            get
            {
                if (Hand && DeathArmView.Instance != null && DeathArmView.Instance.TryGetFingertip(out Vector3 tip, out _))
                {
                    return tip;
                }

                return Hand ? Eye.TransformPoint(new Vector3(0.12f, -0.12f, 0.45f)) : Arsenal.View.Muzzle;
            }
        }

        /// <summary>Lo primero sólido en el punto de mira (suelo, pared, cuerpo caído).</summary>
        protected bool AimPoint(float range, out RaycastHit hit)
        {
            return Physics.Raycast(AimRay, out hit, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        /// <summary>El peatón vivo en el punto de mira o, si no, el más cercano dentro de un cono de <paramref name="assistDegrees"/>.</summary>
        protected bool PickAgent(float range, out Entity agent, out Vector3 chest, float assistDegrees = 6f)
        {
            Ray ray = AimRay;
            float reach = AimPoint(range, out RaycastHit hit) ? hit.distance : range;
            if (!CrowdCommands.TryPickAgent(ray, reach, out agent, out _)
                && !CrowdCommands.TryFindAgentInCone(ray.origin, ray.direction, range, assistDegrees, out agent, out _))
            {
                chest = default;
                return false;
            }

            return TryGetChest(agent, out chest);
        }

        /// <summary>Un peatón vivo al azar cerca de <paramref name="center"/>.</summary>
        protected static bool RandomAgentNear(Vector3 center, float radius, out Entity agent, out Vector3 chest)
        {
            if (CrowdCommands.TryFindRandomAgentInRadius(center, radius, (uint)UnityEngine.Random.Range(1, int.MaxValue), out agent, out _))
            {
                return TryGetChest(agent, out chest);
            }

            chest = default;
            return false;
        }

        /// <summary>Del suelo al pecho de un peatón.</summary>
        protected const float ChestHeight = 1.25f;

        /// <summary>El pecho de un peatón vivo (sus pies más <see cref="ChestHeight"/>).</summary>
        protected static bool TryGetChest(Entity agent, out Vector3 chest)
        {
            if (CrowdCommands.TryGetLivingAgentPosition(agent, out Unity.Mathematics.float3 feet))
            {
                chest = (Vector3)feet + Vector3.up * ChestHeight;
                return true;
            }

            chest = default;
            return false;
        }

        // ------------------------------------------------------------ Caja de herramientas: matar y mover gente

        /// <summary>Muere como con el toque de la mano: sin sangre, la tinta le cubre.</summary>
        protected static bool KillTouch(Entity agent, Vector3 point) => CrowdCommands.KillWithTouch(agent, point);

        /// <summary>Muere de un golpe: cae como muñeco empujado a <paramref name="velocity"/>.</summary>
        protected static bool KillImpact(Entity agent, Vector3 point, Vector3 velocity) => CrowdCommands.KillWithImpact(agent, point, velocity);

        /// <summary>Explosión de granada (mata, lanza cuerpos, asusta, humo y sonido).</summary>
        protected void Blast(Vector3 center, float radius, float impulse) => Arsenal.Blast(center, radius, impulse);

        /// <summary>Mata sin explosión a todos los que hay a menos de <paramref name="radius"/>.</summary>
        protected static void KillAround(Vector3 center, float radius, bool bloodless = true) => CrowdCommands.KillInRadius(center, radius, bloodless);

        protected static void Scare(Vector3 center, float radius) => CrowdCommands.Scare(center, radius);

        /// <summary>Los llama hacia el centro (hay que pedirlo cada frame mientras dure).</summary>
        protected static void Pull(Vector3 center, float radius) => CrowdCommands.Pull(center, radius);

        /// <summary>Se paran a bailar unos segundos.</summary>
        protected static void Dance(Vector3 center, float radius, float seconds) => CrowdCommands.Dance(center, radius, seconds);

        // ------------------------------------------------------------ Caja de herramientas: efectos y sensación

        /// <summary>Retroceso: el arma en la mano y la cámara.</summary>
        protected void Recoil(float model, float camera)
        {
            Arsenal.View.Kick(model);
            Arsenal.Player.AddRecoil(camera, UnityEngine.Random.Range(-0.4f, 0.4f) * camera);
        }

        protected void Shake(float amount) => Arsenal.Player.AddShake(amount);

        protected void MuzzleFlash() => Arsenal.Effects.Muzzle(Muzzle, Eye.forward, 0.2f, Eye);

        protected void Tracer(Vector3 from, Vector3 to) => Arsenal.Effects.Tracer(from, to);

        /// <summary>Un rayo de tinta violeta entre dos puntos, que se apaga en <paramref name="life"/> segundos.</summary>
        protected static void Bolt(Vector3 from, Vector3 to, float life = 0.35f, float width = 0.07f) => LabBolt.Spawn(from, to, InkFx.ShadowViolet, life, width);

        /// <summary>Salpicadura de tinta y una bocanada de humo violeta.</summary>
        protected static void InkBurst(Vector3 point, int drops = 8)
        {
            if (InkFx.Instance == null)
            {
                return;
            }

            InkFx.Instance.Splash(point, Vector3.up, drops, new Vector2(1.2f, 3f), new Vector2(0.03f, 0.07f), InkFx.Ink, 0.9f);
            InkFx.Instance.Smoke(point, 3, 0.25f, new Vector2(0.25f, 0.5f), new Vector2(0.5f, 0.9f), Vector3.up * 0.6f, InkFx.Hex(0x6A5A86));
        }

        /// <summary>Un aro de tinta en el suelo que se dibuja, se queda y se apaga.</summary>
        protected static void Ring(Vector3 center, float radius, float hold, Color? glow = null)
        {
            InkFx.Instance?.Enso(center + Vector3.up * 0.05f, radius * 0.2f, radius, 0.18f, glow ?? InkFx.ShadowViolet, 0.35f, hold, 0.6f);
        }

        // ------------------------------------------------------------ Caja de herramientas: lanzar y esperar

        /// <summary>
        /// Lanza una granada (el modelo de la granada, con la animación del brazo). <paramref name="landed"/> se llama al
        /// acabar la mecha, con el punto donde está.
        /// </summary>
        protected void Throw(float speed, float fuse, Action<Vector3> landed)
        {
            if (Arsenal.View.IsThrowing)
            {
                return;
            }

            Arsenal.Sounds.Pin();
            Arsenal.View.Throw(() =>
            {
                Vector3 start = Eye.TransformPoint(new Vector3(0.08f, 0.02f, 0.55f));
                if (Physics.Linecast(Eye.position, start, out RaycastHit wall, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    start = wall.point + wall.normal * 0.08f;
                }

                GameObject grenade = Arsenal.View.CloneGrenade(start);
                grenade.transform.rotation = Eye.rotation;
                Vector3 velocity = Eye.forward * speed + Vector3.up * 3f;
                grenade.AddComponent<GrenadeProjectile>().Launch(velocity, fuse, Arsenal.Effects, landed, Arsenal.Sounds.Bounce);
            });
        }

        /// <summary>Corrutina que sigue aunque se cambie de arma (zonas, cadenas, cosas que duran).</summary>
        protected Coroutine Run(IEnumerator routine) => _host.StartCoroutine(routine);

        /// <summary>Un deslizador para el panel F1.</summary>
        protected static float Slider(string label, float value, float min, float max)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{label}: {value:0.##}", GUILayout.Width(190f));
            value = GUILayout.HorizontalSlider(value, min, max);
            GUILayout.EndHorizontal();
            return value;
        }
    }
}
