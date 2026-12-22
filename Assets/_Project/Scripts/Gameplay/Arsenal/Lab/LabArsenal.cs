using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay.Lab
{
    /// <summary>
    /// Las armas experimentales (<see cref="LabWeapon"/>). Con 4 se sacan y, otra vez 4, se pasa a la siguiente. Busca solas
    /// todas las clases que heredan de <see cref="LabWeapon"/>: un arma nueva es un archivo.
    ///
    /// En el laboratorio (<see cref="Laboratorio"/>) están todas si se marca «armas sin comprar» en el panel F1. En la partida existe igual, pero en la ranura 4 solo salen
    /// las que se han comprado en el árbol (<see cref="LabWeapon.Owned"/>, como el imán de almas); las demás solo sirven
    /// de herramienta (la guadaña búmeran la usa la guadaña con Q). <see cref="Arsenal"/> le pasa el clic cuando la ranura 4
    /// está en la mano.
    /// </summary>
    public sealed class LabArsenal : MonoBehaviour
    {
        private readonly List<LabWeapon> _weapons = new List<LabWeapon>();
        private float _nextUse;
        private bool _holding;
        private int _index;

        public static LabArsenal Instance { get; private set; }

        /// <summary>Hay alguna arma en la ranura 4: en el laboratorio, todas; en la partida, las compradas.</summary>
        public static bool Available => Instance != null && Instance.AnyUsable();

        /// <summary>Todas, también las que no salen en la ranura 4 (para el panel del laboratorio).</summary>
        public IReadOnlyList<LabWeapon> Weapons => _weapons;

        /// <summary>La elegida (índice en <see cref="Weapons"/>); si ya no se puede usar, la primera que sí.</summary>
        public int Index
        {
            get
            {
                if (_weapons.Count == 0)
                {
                    return 0;
                }

                int index = Mathf.Clamp(_index, 0, _weapons.Count - 1);
                return Usable(_weapons[index]) ? index : NextUsable(index, 1);
            }
        }

        public LabWeapon Current => _weapons.Count > 0 ? _weapons[Index] : null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void CreateInstance()
        {
            if (FindAnyObjectByType<LabArsenal>() == null)
            {
                new GameObject(nameof(LabArsenal)).AddComponent<LabArsenal>();
            }
        }

        private void Awake()
        {
            Instance = this;
            IEnumerable<Type> types = typeof(LabWeapon).Assembly.GetTypes()
                .Where(type => type.IsSubclassOf(typeof(LabWeapon)) && !type.IsAbstract && type.GetConstructor(Type.EmptyTypes) != null)
                .OrderBy(type => type.Name, StringComparer.Ordinal);
            foreach (Type type in types)
            {
                var weapon = (LabWeapon)Activator.CreateInstance(type);
                weapon.Bind(this);
                _weapons.Add(weapon);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>Sale en la ranura 4: las compradas y, en el laboratorio con las armas sin comprar, todas.</summary>
        public static bool Usable(LabWeapon weapon) => weapon != null && ((Laboratorio.Active && Laboratorio.FreeWeapons) || weapon.Owned);

        private bool AnyUsable()
        {
            foreach (LabWeapon weapon in _weapons)
            {
                if (Usable(weapon))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>La primera que se puede usar desde <paramref name="from"/> (incluida) en la dirección <paramref name="step"/>.</summary>
        private int NextUsable(int from, int step)
        {
            int count = _weapons.Count;
            for (int i = 0; i < count; i++)
            {
                int index = ((from + i * step) % count + count) % count;
                if (Usable(_weapons[index]))
                {
                    return index;
                }
            }

            return Mathf.Clamp(from, 0, count - 1);
        }

        /// <summary>El arma de tipo <typeparamref name="T"/>, salga o no en la ranura 4.</summary>
        public T Find<T>() where T : LabWeapon
        {
            foreach (LabWeapon weapon in _weapons)
            {
                if (weapon is T found)
                {
                    return found;
                }
            }

            return null;
        }

        /// <summary>Elige el arma de tipo <typeparamref name="T"/> para la ranura 4, si se puede usar.</summary>
        public bool Pick<T>() where T : LabWeapon
        {
            int index = _weapons.FindIndex(weapon => weapon is T);
            if (index < 0 || !Usable(_weapons[index]))
            {
                return false;
            }

            Select(index);
            return true;
        }

        public void Select(int index)
        {
            if (_weapons.Count == 0)
            {
                return;
            }

            Current?.OnRelease();
            _holding = false;
            _index = NextUsable(index, 1);
        }

        public void Next() => Select(Index + 1);

        /// <summary>Cada frame con la ranura 4 en la mano y el juego en marcha (lo llama <see cref="Arsenal"/>).</summary>
        internal void Drive(bool canAct)
        {
            LabWeapon weapon = Current;
            Mouse mouse = Mouse.current;
            if (weapon == null || mouse == null || !Usable(weapon))
            {
                return;
            }

            weapon.Tick();
            if (_holding && !mouse.leftButton.isPressed)
            {
                _holding = false;
                weapon.OnRelease();
            }

            if (!canAct)
            {
                return;
            }

            if (mouse.rightButton.wasPressedThisFrame)
            {
                weapon.OnAltPress();
            }

            if (Time.time < _nextUse)
            {
                return;
            }

            if (mouse.leftButton.wasPressedThisFrame)
            {
                _holding = true;
                _nextUse = Time.time + weapon.Interval;
                weapon.OnPress();
            }
            else if (_holding && mouse.leftButton.isPressed)
            {
                _nextUse = Time.time + weapon.Interval;
                weapon.OnHold();
            }
        }
    }
}
