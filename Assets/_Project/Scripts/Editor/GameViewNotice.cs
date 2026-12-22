using System;
using UnityEditor;
using UnityEngine;

namespace GranVia.EditorTools
{
    /// <summary>
    /// Avisos sobre la vista Game (el rótulo gris que se desvanece) y una marca en su pestaña, para saber
    /// desde el juego que una captura o una grabación ha ido bien. Son del editor: no salen en las imágenes.
    /// </summary>
    internal static class GameViewNotice
    {
        private static Type _gameViewType;
        private static GUIContent _originalTitle;

        private static EditorWindow FindGameView()
        {
            _gameViewType ??= typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            if (_gameViewType == null)
            {
                return null;
            }

            // Sin GetWindow: no hay que cambiar el foco ni abrir una vista nueva.
            UnityEngine.Object[] views = Resources.FindObjectsOfTypeAll(_gameViewType);
            EditorWindow focused = EditorWindow.focusedWindow;
            if (focused != null && focused.GetType() == _gameViewType)
            {
                return focused;
            }

            return views.Length > 0 ? views[0] as EditorWindow : null;
        }

        public static void Show(string text, double seconds = 2.0)
        {
            EditorWindow view = FindGameView();
            if (view != null)
            {
                view.ShowNotification(new GUIContent(text), seconds);
                view.Repaint();
            }
        }

        /// <summary>Texto en la pestaña de la vista Game (null la deja como estaba).</summary>
        public static void SetTabLabel(string text)
        {
            EditorWindow view = FindGameView();
            if (view == null)
            {
                return;
            }

            if (text == null)
            {
                if (_originalTitle != null)
                {
                    view.titleContent = _originalTitle;
                    _originalTitle = null;
                }

                return;
            }

            _originalTitle ??= new GUIContent(view.titleContent);
            view.titleContent = new GUIContent(text, _originalTitle.image);
        }
    }
}
