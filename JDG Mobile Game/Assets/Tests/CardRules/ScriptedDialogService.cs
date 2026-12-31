using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using JDG.Application.Cards;
using JDG.Application.Services;

namespace JDG.CardRules
{
    /// <summary>
    /// F69: the dialogs of a game played without a screen. Every callback runs before the call returns: a window takes the
    /// next answer queued with <see cref="Choose"/> (by default the first cards of its list), a question takes the next one
    /// queued with <see cref="Say"/> (by default yes). Every dialog is recorded in <see cref="Shown"/>.
    /// </summary>
    public sealed class ScriptedDialogService : IDialogService
    {
        private readonly Queue<string[]> _windows = new Queue<string[]>();
        private readonly Queue<bool> _answers = new Queue<bool>();
        private readonly Queue<string> _buttons = new Queue<string>();
        private readonly List<string> _shown = new List<string>();
        private readonly List<string> _errors;
        private readonly Func<Guid, string> _titleOfId;

        /// <summary>
        /// Starts with the list that receives the errors of the dialogs (windows asked to show a card they do not offer),
        /// and the lookup that names the card of an id for <see cref="ShowCardSelectorAsync"/> (the game has none: an id is then its own title).
        /// </summary>
        public ScriptedDialogService(List<string> errors, Func<Guid, string> titleOfId = null)
        {
            _errors = errors;
            _titleOfId = titleOfId ?? (id => id.ToString());
        }

        /// <summary>One line per dialog, in order: <c>window "title": [titles]</c> (then <c> (order)</c>) or <c>message "title": "text"</c> (then <c> [buttons]</c> when they have names of their own).</summary>
        public IReadOnlyList<string> Shown => _shown;

        /// <summary>Queues the answer of the next card window: the titles to pick, in this order.</summary>
        public void Choose(string[] titles)
        {
            _windows.Enqueue(titles ?? new string[0]);
        }

        /// <summary>Queues the answer of the next question: yes or no.</summary>
        public void Say(bool yes)
        {
            _answers.Enqueue(yes);
        }

        /// <summary>Queues the button to press in the next question whose buttons have names of their own.</summary>
        public void Press(string button)
        {
            _buttons.Enqueue(button);
        }

        /// <summary>Forgets the queued answers and the recorded dialogs.</summary>
        public void Reset()
        {
            _windows.Clear();
            _answers.Clear();
            _buttons.Clear();
            _shown.Clear();
        }

        private bool NextAnswer() => _answers.Count == 0 || _answers.Dequeue();

        // The one rule of every card window, callback or async: record it, then take the next queued answer. Without one the
        // answer is the first cards of the list (every card with an order). It returns the indexes picked in the list, or null
        // when a title is not offered (recorded in the errors: the window stays unanswered). An empty queued answer sets declined.
        private List<int> Answer(string title, List<string> titles, bool order, int number, out bool declined)
        {
            declined = false;
            var line = new StringBuilder();
            line.Append($"window \"{title}\": [{string.Join(", ", titles)}]");
            if (order) line.Append(" (order)");
            _shown.Add(line.ToString());

            if (_windows.Count == 0)
                return Enumerable.Range(0, order ? titles.Count : Math.Min(titles.Count, Math.Max(1, number))).ToList();

            var wanted = _windows.Dequeue();
            declined = wanted.Length == 0;
            var picked = new List<int>();
            foreach (var wantedTitle in wanted)
            {
                var normalized = wantedTitle?.Normalize(NormalizationForm.FormC);
                var index = -1;
                for (var i = 0; i < titles.Count && index < 0; i++)
                {
                    if (!picked.Contains(i) && titles[i].Normalize(NormalizationForm.FormC) == normalized) index = i;
                }

                if (index < 0)
                {
                    _errors.Add($"window \"{title}\": {wantedTitle} not offered");
                    return null;
                }

                picked.Add(index);
            }

            return picked;
        }

        private static string TitleOf(object card)
        {
            if (card is IInGameCard inGame) return inGame.Title;
            return card?.ToString() ?? "";
        }

        /// <inheritdoc />
        public Task<bool> ShowMessageBoxAsync(string title, string message, MessageBoxType type)
        {
            _shown.Add($"message \"{title}\": \"{message}\"");
            return Task.FromResult(type == MessageBoxType.Ok || NextAnswer());
        }

        /// <inheritdoc />
        public Task<List<Guid>> ShowCardSelectorAsync(JDG.Application.Services.CardSelectorConfig config)
        {
            var ids = config?.CardIds ?? new List<Guid>();
            // MaxSelection is what DialogService gives the window as its number of cards to pick (NumberCardSelection)
            var picked = Answer(config?.Title, ids.Select(_titleOfId).ToList(), false, config?.MaxSelection ?? 1, out var declined);
            if (picked == null || (declined && config != null && config.AllowCancel)) return Task.FromResult<List<Guid>>(null);
            return Task.FromResult(picked.Select(index => ids[index]).ToList());
        }

        /// <inheritdoc />
        public Task<bool> ShowConfirmAsync(string message)
        {
            _shown.Add($"message \"\": \"{message}\"");
            return Task.FromResult(NextAnswer());
        }

        /// <inheritdoc />
        public Task ShowInfoAsync(string message)
        {
            _shown.Add($"message \"\": \"{message}\"");
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public void ShowMessageBox(object canvas, MessageBoxOptions options)
        {
            var buttons = new[]
            {
                (Shown: options.ShowPositiveButton, Name: options.PositiveButtonText, Act: options.OnPositive),
                (Shown: options.ShowOkButton, Name: options.OkButtonText, Act: options.OnOk),
                (Shown: options.ShowNegativeButton, Name: options.NegativeButtonText, Act: options.OnNegative)
            }.Where(button => button.Shown && button.Name != null).ToList();
            var named = options.PositiveButtonText == null ? "" : $" [{string.Join(" | ", buttons.Select(button => button.Name))}]";
            _shown.Add($"message \"{options.Title}\": \"{options.Message}\"{named}");
            if (buttons.Count > 0 && _buttons.Count > 0)
            {
                var wanted = _buttons.Dequeue();
                if (buttons.All(button => button.Name != wanted)) _errors.Add($"message \"{options.Message}\": no button {wanted}");
                else buttons.First(button => button.Name == wanted).Act?.Invoke();
                return;
            }

            if (options.ShowPositiveButton || options.ShowNegativeButton)
            {
                var action = NextAnswer() ? options.OnPositive : options.OnNegative;
                action?.Invoke();
            }
            else
            {
                options.OnOk?.Invoke();
            }
        }

        /// <inheritdoc />
        public void ShowCardSelector(object canvas, CardSelectorOptions options)
        {
            var cards = options.Cards ?? new List<object>();
            var indexes = Answer(options.Title, cards.Select(TitleOf).ToList(), options.ShowOrder, options.NumberCardSelection, out var declined);
            if (indexes == null) return;
            if (declined && options.ShowNegativeButton && options.OnNegative != null)
            {
                options.OnNegative();
                return;
            }

            var picked = indexes.Select(index => cards[index]).ToList();

            var single = options.OnOkSingle ?? options.OnPositiveSingle;
            var multiple = options.OnOkMultiple ?? options.OnPositiveMultiple;
            if (options.NumberCardSelection > 1 || options.ShowOrder)
            {
                if (multiple != null) multiple(picked);
                else if (single != null && picked.Count > 0) single(picked[0]);
            }
            else if (single != null)
            {
                if (picked.Count > 0) single(picked[0]);
            }
            else
            {
                multiple?.Invoke(picked);
            }
        }

        /// <inheritdoc />
        public void ShowMessageBoxLegacy(object canvas, object config)
        {
            _shown.Add($"legacy {config?.GetType().Name}");
        }

        /// <inheritdoc />
        public void ShowCardSelectorLegacy(object canvas, object config)
        {
            _shown.Add($"legacy {config?.GetType().Name}");
        }
    }
}
