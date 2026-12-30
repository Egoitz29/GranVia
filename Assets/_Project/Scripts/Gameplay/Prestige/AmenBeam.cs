using System.Collections.Generic;
using GranVia.Crowd;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using Random = UnityEngine.Random;

namespace GranVia.Gameplay
{
    /// <summary>
    /// Amén (<see cref="PrestigeSkill.Amen"/>): el rayo de la minigun con los cañones al rojo. Atraviesa a todos los que pilla hasta la
    /// primera pared. Con plomo maldito deja un reguero de explosiones. Lo maneja <see cref="Minigun"/>.
    /// </summary>
    internal sealed class AmenBeam
    {
        private const float Range = 220f;
        private const float Tick = 0.08f;
        private const float BlastEvery = 0.12f;
        private const int MaxPerTick = 6;
        private const float Impulse = 8f;

        private readonly Arsenal _arsenal;
        private readonly List<(Entity agent, float3 point, float along)> _inside = new List<(Entity, float3, float)>();
        private LineRenderer _ink;
        private LineRenderer _body;
        private LineRenderer _core;
        private float _nextTick;
        private float _nextBlast;
        private float _strength;

        public AmenBeam(Arsenal arsenal) => _arsenal = arsenal;

        public bool Lit { get; private set; }

        public void Fire(Transform eye, Vector3 muzzle)
        {
            if (!Lit)
            {
                Lit = true;
                _arsenal.Sounds.Explode(12f, 0.7f);
                _arsenal.Player.AddShake(0.5f);
            }

            Vector3 direction = eye.forward;
            float reach = Prestige.SolidDistance(eye.position, direction, Range, out RaycastHit wall);
            Vector3 end = eye.position + direction * reach;
            if (Time.time >= _nextTick)
            {
                _nextTick = Time.time + Tick;
                Burn(eye.position, end, direction);
                if (reach < Range)
                {
                    _arsenal.Effects.StoneHit(wall.point, wall.normal);
                }
            }

            _strength = Mathf.MoveTowards(_strength, 1f, Time.deltaTime * 9f);
            Draw(muzzle, end);
        }

        /// <summary>Fotograma sin rayo: se apaga.</summary>
        public void Rest()
        {
            Lit = false;
            if (_strength <= 0f)
            {
                return;
            }

            _strength = Mathf.MoveTowards(_strength, 0f, Time.deltaTime * 7f);
            Widths();
        }

        private void Burn(Vector3 from, Vector3 to, Vector3 direction)
        {
            float half = 0.5f * Prestige.Values.AmenWidth;
            CrowdCommands.CollectAgentsInSweep(from, to, half, half, _inside);
            int burnt = 0;
            Vector3 blast = default;
            foreach ((Entity agent, float3 point, float _) in _inside)
            {
                if (!CrowdCommands.KillWithImpact(agent, point, direction * Impulse + Vector3.up * 1.5f, massive: true))
                {
                    continue;
                }

                if (Random.Range(0, burnt + 1) == 0)
                {
                    blast = point;
                }

                if (burnt < 4)
                {
                    BloodStains.Instance?.Spray(point, direction, 1f);
                }

                if (++burnt >= MaxPerTick)
                {
                    break;
                }
            }

            if (burnt > 0)
            {
                _arsenal.Sounds.BodyImpact(8f);
                if (_arsenal.CursedLevel > 0 && Time.time >= _nextBlast)
                {
                    _nextBlast = Time.time + BlastEvery;
                    _arsenal.Blast(blast, Arsenal.CursedRadiusAt(_arsenal.CursedLevel), 6f, shot: true);
                }
            }
        }

        // ------------------------------------------------------------ Cómo se ve

        private void Draw(Vector3 from, Vector3 to)
        {
            if (_body == null)
            {
                Build();
            }

            float length = Mathf.Max(0.5f, Vector3.Distance(from, to));
            // De la boca del arma sale fino: pegado a la cámara, a todo su ancho taparía la vista.
            float open = Mathf.Clamp(9f / length, 0.05f, 0.9f);
            var curve = new AnimationCurve(new Keyframe(0f, 0.05f), new Keyframe(open, 1f), new Keyframe(1f, 1f));
            foreach (LineRenderer line in new[] { _ink, _body, _core })
            {
                line.widthCurve = curve;
                line.positionCount = 3;
                line.SetPosition(0, from);
                line.SetPosition(1, Vector3.Lerp(from, to, open));
                line.SetPosition(2, to);
            }

            Widths();
        }

        private void Widths()
        {
            float width = Prestige.Values.AmenWidth * _strength * Random.Range(0.86f, 1.08f);
            _ink.widthMultiplier = width * 1.25f;
            _body.widthMultiplier = width * 0.8f;
            _core.widthMultiplier = width * 0.34f;
            _ink.enabled = _body.enabled = _core.enabled = _strength > 0.01f;
        }

        private void Build()
        {
            var root = new GameObject("Amén").transform;
            root.SetParent(_arsenal.transform, false);
            _ink = Line(root, InkFx.Painted("Amén: tinta", InkFx.Stroke), InkFx.Hex(0x1B1226, 0.9f), 3000);
            _body = Line(root, InkFx.Additive("Amén: rayo", Texture2D.whiteTexture, 1.5f, true), InkFx.ShadowViolet, 3001);
            _core = Line(root, InkFx.Additive("Amén: corazón", Texture2D.whiteTexture, 2.6f, true), InkFx.Hex(0xF4ECFF), 3002);
        }

        private static LineRenderer Line(Transform root, Material material, Color color, int queue)
        {
            var child = new GameObject(material.name);
            child.transform.SetParent(root, false);
            var line = child.AddComponent<LineRenderer>();
            material.SetFloat("_Additive", 0f);
            material.renderQueue = queue;
            line.sharedMaterial = material;
            line.textureMode = LineTextureMode.Stretch;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.startColor = line.endColor = color;
            return line;
        }
    }
}
