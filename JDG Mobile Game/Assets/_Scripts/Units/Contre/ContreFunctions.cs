using System;
using JDG.Application;
using JDG.Application.Services;
using JDG.Domain.Events;
using UnityEngine;
using VContainer;

namespace Cards.ContreCards
{
    /// <summary>
    /// Surfaces feedback for Contre (counter) card resolution.
    /// Card movement (hand -> graveyard) and board-state effects are already
    /// visible reactively via ObservableCollection-driven events; the one gap
    /// this closes is telling the player when a Contre card fizzled.
    /// </summary>
    public class ContreFunctions : MonoBehaviour
    {
        [SerializeField] private Transform canvas;

        private ILocalizationService _localizationService;
        private IDialogService _dialogService;
        private IEventBus _eventBus;
        private IDisposable _contreResolvedSubscription;

        [Inject]
        public void Construct(
            ILocalizationService localizationService,
            IDialogService dialogService,
            IEventBus eventBus)
        {
            _localizationService = localizationService;
            _dialogService = dialogService;
            _eventBus = eventBus;
        }

        private void Start()
        {
            _contreResolvedSubscription = _eventBus.Subscribe<ContreCardResolvedEvent>(OnContreCardResolved);
        }

        private void OnDestroy()
        {
            _contreResolvedSubscription?.Dispose();
        }

        private void OnContreCardResolved(ContreCardResolvedEvent evt)
        {
            // This warning is for a card left without a target: a card cancelled by another Contre had one
            if (evt.Executed || evt.Cancelled) return;

            Debug.LogWarning($"[ContreFunctions] Contre card fizzled: {evt.Message}");

            _dialogService.ShowMessageBox(canvas, new MessageBoxOptions
            {
                Title = _localizationService.GetLocalizedValue(LocalizationKeys.WARNING_TITLE),
                Message = _localizationService.GetLocalizedValue(LocalizationKeys.WARNING_CONTRE_NO_EFFECT_MESSAGE),
                ShowOkButton = true
            });
        }
    }
}
