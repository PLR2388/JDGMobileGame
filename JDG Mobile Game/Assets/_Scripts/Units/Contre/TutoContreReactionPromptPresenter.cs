using System.Collections;
using JDG.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace Cards.ContreCards
{
    /// <summary>
    /// The opponent of the tutorial is played by the game: the screens of a reaction answer by themselves with Le cancer,
    /// slowly enough to be read, and the player only watches.
    /// </summary>
    public class TutoContreReactionPromptPresenter : ContreReactionPromptPresenter
    {
        private const int ShieldSortingOrder = 700; // over the card picker, 600
        private const float MessageSeconds = 2.5f;
        private const float CardSeconds = 4f;
        private const float PressSeconds = 0.35f;

        private GameObject _shield;

        protected override void ShowReactScreen(CardOwner waiting)
        {
            base.ShowReactScreen(waiting);
            _message.SetText(string.Format(Loc("CONTRE_TUTORIAL_REACT"), PlayerNumber(waiting))); // nobody to give the phone to
            StopTheTouches();
            StartCoroutine(Answer());
        }

        /// <summary>The player never gave the phone: the board comes back at once.</summary>
        protected override void ShowReturnScreen(CardOwner active)
        {
            _shield.SetActive(false);
            HideOverlay();
        }

        private IEnumerator Answer()
        {
            yield return new WaitForSeconds(MessageSeconds);
            yield return ShowPressed(_primary.transform);
            TakePressesNow();
            _primary.onClick.Invoke();

            yield return new WaitForSeconds(CardSeconds);
            var card = cardPicker.CardNamed(CardNameMappings.CardNameMap[CardNames.LeCancer]);
            yield return ShowPressed(card.transform);
            cardPicker.TakePressesNow();
            card.OnPointerUp(null);
        }

        private static IEnumerator ShowPressed(Transform target)
        {
            target.localScale = Vector3.one * 0.92f;
            yield return new WaitForSeconds(PressSeconds);
            target.localScale = Vector3.one;
        }

        private void StopTheTouches()
        {
            if (_shield == null)
            {
                _shield = new GameObject("TutoContreShield", typeof(Canvas), typeof(GraphicRaycaster), typeof(Image));
                var canvas = _shield.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = ShieldSortingOrder;
                _shield.GetComponent<Image>().color = Color.clear;
            }
            _shield.SetActive(true);
        }
    }
}
