using System;
using UnityEngine;
using UnityEngine.UI;

namespace Menu
{
    /// <summary>
    /// In the menus, the Back key of Android does what the "Retour" button of the screen shown does.
    /// The first screen has none: the key changes nothing there.
    /// </summary>
    public class MenuBackKey : MonoBehaviour
    {
        private const string BackButton = "BackButton"; // the name of "Retour" in every screen of the menus

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape)) GoBack();
        }

        public void GoBack()
        {
            if (OpenDialogWindow.AnyOpen) return;

            var shown = Array.Find(FindObjectsByType<Button>(FindObjectsSortMode.None),
                button => button.name == BackButton && button.IsInteractable());
            if (shown != null) shown.onClick.Invoke();
        }
    }
}
