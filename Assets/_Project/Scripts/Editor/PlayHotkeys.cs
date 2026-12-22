using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Teclas de las herramientas del editor que se pulsan desde el juego (capturas, vídeo).
    ///
    /// No se puede mirar <c>Keyboard.current[tecla].isPressed</c> desde EditorApplication.update: en Play, con la
    /// vista Game enfocada, el Input System guarda el teclado en el estado del juego y desde el editor se lee el
    /// estado del editor, donde esas teclas nunca aparecen. Aquí se escuchan los eventos de teclado según llegan
    /// (InputSystem.onEvent), vayan a donde vayan, y la acción se ejecuta después en el bucle del editor.
    /// Solo cuentan en Play y sin Shift, Ctrl ni Alt (Shift+F9 borra la partida, por ejemplo).
    /// </summary>
    [InitializeOnLoad]
    internal static class PlayHotkeys
    {
        private sealed class Binding
        {
            public Func<Key> Key;
            public Action Action;
            public bool Down;
        }

        private static readonly List<Binding> Bindings = new List<Binding>();
        private static readonly Queue<Action> Pending = new Queue<Action>();

        static PlayHotkeys()
        {
            InputSystem.onEvent += OnEvent;
            EditorApplication.update += Flush;
        }

        /// <summary><paramref name="key"/> se consulta en cada pulsación, para que valga el cambio en la ventana.</summary>
        public static void Register(Func<Key> key, Action action)
        {
            Bindings.Add(new Binding { Key = key, Action = action });
        }

        private static void OnEvent(InputEventPtr eventPtr, InputDevice device)
        {
            if (!EditorApplication.isPlaying || !(device is Keyboard keyboard)
                || (!eventPtr.IsA<StateEvent>() && !eventPtr.IsA<DeltaStateEvent>()))
            {
                return;
            }

            foreach (Binding binding in Bindings)
            {
                Key key = binding.Key();
                if (key == Key.None)
                {
                    continue;
                }

                KeyControl control = keyboard[key];
                if (!control.ReadValueFromEvent(eventPtr, out float value))
                {
                    continue; // Este evento no trae esa tecla.
                }

                bool down = value >= control.pressPointOrDefault;
                if (down && !binding.Down && !Held(keyboard.shiftKey, eventPtr) && !Held(keyboard.ctrlKey, eventPtr)
                    && !Held(keyboard.altKey, eventPtr))
                {
                    Pending.Enqueue(binding.Action);
                }

                binding.Down = down;
            }
        }

        private static bool Held(ButtonControl control, InputEventPtr eventPtr)
        {
            return control.ReadValueFromEvent(eventPtr, out float value) ? value >= control.pressPointOrDefault : control.isPressed;
        }

        private static void Flush()
        {
            while (Pending.Count > 0)
            {
                Pending.Dequeue()();
            }
        }
    }
}
