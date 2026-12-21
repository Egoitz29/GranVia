using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GranVia.Gameplay.Lab
{
    /// <summary>
    /// Las armas experimentales (<see cref="LabWeapon"/>): solo existen en el laboratorio. Con 4 se sacan y, otra vez 4, se
    /// pasa a la siguiente. Busca solas todas las clases que heredan de <see cref="LabWeapon"/>: un arma nueva es un archivo.
    /// La crea <see cref="Laboratorio"/>; <see cref="Arsenal"/> le pasa el clic cuando la ranura 4 está en la mano.
    /// </summary>
    public sealed class LabArsenal : MonoBehaviour
    {
        private readonly List<LabWeapon> _weapons = new List<LabWeapon>();
        private float _nextUse;
        private bool _holding;

        public static LabArsenal Instance { get; private set; }

        /// <summary>Hay alguna arma experimental (solo en el laboratorio).</summary>
        public static bool Available => Instance != null && Instance._weapons.Count > 0;

        public IReadOnlyList<LabWeapon> Weapons => _weapons;

        public int Index { get; private set; }

        public LabWeapon Current => _weapons.Count > 0 ? _weapons[Mathf.Clamp(Index, 0, _weapons.Count - 1)] : null;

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

        public void Select(int index)
        {
            if (_weapons.Count == 0)
            {
                return;
            }

            Current?.OnRelease();
            _holding = false;
            Index = (index % _weapons.Count + _weapons.Count) % _weapons.Count;
        }

        public void Next() => Select(Index + 1);

        /// <summary>Cada frame con la ranura 4 en la mano y el juego en marcha (lo llama <see cref="Arsenal"/>).</summary>
        internal void Drive(bool canAct)
        {
            LabWeapon weapon = Current;
            Mouse mouse = Mouse.current;
            if (weapon == null || mouse == null)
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
