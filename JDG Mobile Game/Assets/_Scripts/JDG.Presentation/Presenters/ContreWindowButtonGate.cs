using UnityEngine;

namespace JDG.Presentation.Presenters
{
    /// <summary>
    /// Hides the next-phase button while a Contre reaction window is open and restores it to
    /// its state from before the window opened (it may already have been hidden by another
    /// modal such as the card selector).
    /// </summary>
    public sealed class ContreWindowButtonGate
    {
        private readonly GameObject _button;
        private bool _wasActive;
        private bool _isOpen;

        public ContreWindowButtonGate(GameObject button)
        {
            _button = button;
        }

        /// <summary>
        /// Shows or hides the button from what the game knows now, with no memory of its previous state: a window
        /// that opened while the button was already hidden would otherwise hide it for good.
        /// </summary>
        public void SetBlocked(bool isBlocked)
        {
            if (_button != null) _button.SetActive(!isBlocked);
        }

        public void OnWindowOpened()
        {
            if (_button == null || _isOpen) return;
            _isOpen = true;
            _wasActive = _button.activeSelf;
            _button.SetActive(false);
        }

        public void OnWindowClosed()
        {
            if (_button == null || !_isOpen) return;
            _isOpen = false;
            _button.SetActive(_wasActive);
        }
    }
}
