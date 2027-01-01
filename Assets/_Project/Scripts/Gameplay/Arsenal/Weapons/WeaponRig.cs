using System.Collections.Generic;
using UnityEngine;

namespace GranVia.Gameplay
{
    /// <summary>Una pieza suelta del FBX de un arma, con la postura con la que viene.</summary>
    internal sealed class WeaponPart
    {
        public Transform Transform;
        public Vector3 Position;
        public Quaternion Rotation;

        public void Move(Vector3 offset) => Transform.SetLocalPositionAndRotation(Position + offset, Rotation);

        /// <summary>Gira sobre su origen alrededor del eje x del arma (positivo: lo de arriba va hacia delante).</summary>
        public void Turn(float degrees) => Transform.SetLocalPositionAndRotation(Position, Quaternion.AngleAxis(degrees, Vector3.right) * Rotation);

        /// <summary>Gira sobre su origen alrededor de su propio eje x (un dedo que viene girado como su nudillo: se dobla hacia la palma).</summary>
        public void Bend(float degrees) => Transform.SetLocalPositionAndRotation(Position, Rotation * Quaternion.AngleAxis(degrees, Vector3.right));
    }

    /// <summary>
    /// La animación por código de un arma. Cada una tiene su carpeta en Weapons/ con su rig y su
    /// <c>…Motion</c> (un ScriptableObject en Resources/Arsenal/&lt;Arma&gt;/ con todos los números:
    /// se pueden tocar en juego y se quedan). <see cref="WeaponView"/> hace lo común a todas:
    /// cargarlas, sacarlas y guardarlas, la inercia al girar la vista y el retroceso.
    /// </summary>
    internal abstract class WeaponRig
    {
        private readonly Dictionary<string, WeaponPart> _parts;

        protected WeaponRig(WeaponView view, string name, Transform holder, Dictionary<string, WeaponPart> parts)
        {
            View = view;
            Name = name;
            Holder = holder;
            _parts = parts;
        }

        protected WeaponView View { get; }

        /// <summary>Nombre del arma y prefijo de sus piezas (Pistol, Pistol_Mag...).</summary>
        public string Name { get; }

        /// <summary>El objeto que se mueve con todas las piezas del arma dentro.</summary>
        public Transform Holder { get; }

        /// <summary>Lo que sigue la mano del brazo mientras el arma está fuera.</summary>
        public virtual Transform Hand => Holder;

        /// <summary>Está haciendo algo que no deja usar el arma (recargar, lanzar).</summary>
        public virtual bool Busy => false;

        /// <summary>Saca y guarda el arma con su propia animación (sin el giro desde abajo de <see cref="WeaponView.Place"/>).</summary>
        public virtual bool AnimatesRaise => false;

        /// <summary>La sangre que lleva encima (0 limpia); <see cref="WeaponView"/> la quita al cambiar de arma. Las que no se manchan, siempre 0.</summary>
        public virtual int BloodLevel
        {
            get => 0;
            set { }
        }

        /// <summary>Al cambiar de arma, sin ninguna a la vista: queda limpia.</summary>
        public virtual void CleanBlood() => BloodLevel = 0;

        /// <summary>Lo que tarda en sacarse y en guardarse (segundos).</summary>
        public virtual float RaiseTime => 1f / 4.6f;

        public virtual float LowerTime => 1f / 9f;

        /// <summary>La pieza <c>&lt;Arma&gt;_&lt;suffix&gt;</c>, o el cuerpo del arma sin sufijo; null si no está.</summary>
        protected WeaponPart Part(string suffix = null)
        {
            string key = string.IsNullOrEmpty(suffix) ? Name : Name + "_" + suffix;
            return _parts.TryGetValue(key, out WeaponPart part) ? part : null;
        }

        /// <summary>Una pieza del FBX por su nombre completo; null si no está.</summary>
        internal Transform Piece(string name) => _parts.TryGetValue(name, out WeaponPart part) ? part.Transform : null;

        /// <summary>Una copia del arma con cada pieza en su sitio, aunque la de verdad esté a media recarga.</summary>
        public GameObject CloneAtRest()
        {
            GameObject copy = Object.Instantiate(Holder.gameObject);
            foreach (WeaponPart part in _parts.Values)
            {
                if (part.Transform != null && part.Transform.parent == Holder)
                {
                    Transform piece = copy.transform.GetChild(part.Transform.GetSiblingIndex());
                    piece.SetLocalPositionAndRotation(part.Position, part.Rotation);
                    piece.gameObject.SetActive(true);
                }
            }

            return copy;
        }

        protected Vector3 MarkerPosition(string suffix)
        {
            WeaponPart part = Part(suffix);
            return part != null ? part.Transform.position : View.Root.position;
        }

        /// <summary>Cada fotograma mientras el arma está en la mano.</summary>
        public virtual void Animate(float deltaTime)
        {
        }

        /// <summary>Cada fotograma, esté o no en la mano (después de <see cref="Animate"/>).</summary>
        public virtual void Tick(float deltaTime)
        {
        }

        /// <summary>Al cambiar de arma: deja lo que estuviera haciendo.</summary>
        public virtual void Cancel()
        {
        }

        public virtual void Dispose()
        {
        }

        /// <summary>0 → 1 pasándose un poco al final.</summary>
        internal static float BackOut(float x, float overshoot = 1.4f)
        {
            x = Mathf.Clamp01(x) - 1f;
            return 1f + x * x * ((overshoot + 1f) * x + overshoot);
        }

        /// <summary>Sube y baja (0 → 1 → 0) mientras x va de 0 a 1.</summary>
        protected static float Hump(float x) => x <= 0f || x >= 1f ? 0f : Mathf.Sin(x * Mathf.PI);

        protected static T LoadMotion<T>(string weapon) where T : ScriptableObject
        {
            string path = $"Arsenal/{weapon}/{weapon}Motion";
            var motion = Resources.Load<T>(path);
            if (motion == null)
            {
                Debug.LogWarning($"{nameof(WeaponRig)}: falta Resources/{path}.asset; se usan los valores por defecto de {typeof(T).Name}.");
                motion = ScriptableObject.CreateInstance<T>();
            }

            return motion;
        }
    }
}
