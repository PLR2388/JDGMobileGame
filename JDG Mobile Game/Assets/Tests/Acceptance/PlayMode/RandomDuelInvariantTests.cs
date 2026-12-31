using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace JDG.Acceptance.PlayMode
{
    /// <summary>
    /// Whole duels of two players in Game.unity, played at random with the controls of the scene: the hand, the board, every
    /// window and every screen of the Contre cards. After each action the rules that hold in any duel are checked; a failure
    /// gives the seed, the last actions and both boards. JDG_FUZZ_SEEDS="first:count" plays other seeds than the default ones.
    /// Game types are reached by name and reflection.
    /// </summary>
    [TestFixture]
    public class RandomDuelInvariantTests
    {
        private const float SceneTimeoutSeconds = 30f;
        private const int DeckCards = 30;
        private const float MaxLife = 30f;
        private const int LastActions = 40;
        private const int FramesToAnswer = 150;     // five seconds of the game: longer than any of its waits
        private const int ActionsWithoutChange = 300;
        private const int MaxActions = 6000;        // an empty pile ends every duel long before
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        private static readonly Dictionary<string, Type> Types = new Dictionary<string, Type>();
        private static readonly Dictionary<(Type, string), MemberInfo> Members = new Dictionary<(Type, string), MemberInfo>();

        private readonly List<Action> _cleanUp = new List<Action>(); // not a finally: a nested coroutine that asserts skips it
        private readonly List<string> _actions = new List<string>();
        private readonly List<string> _faults = new List<string>();
        private readonly SortedDictionary<string, int> _counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<object, string> _lastPlace = new Dictionary<object, string>(ReferenceComparer.Instance);
        private readonly Dictionary<object, bool> _belongsToOne = new Dictionary<object, bool>(ReferenceComparer.Instance);
        private readonly HashSet<object> _triedThisTurn = new HashSet<object>(ReferenceComparer.Instance);
        private readonly HashSet<object> _lateByATurn = new HashSet<object>(ReferenceComparer.Instance);

        private object _container, _state, _loop, _menu, _input, _prompt, _picker, _hand, _selection, _resolution, _bus, _localization, _executor, _screen, _combat;
        private List<Component> _cardsOfTheTable;
        private object _one, _two, _lifeOne, _lifeTwo;
        private Dictionary<string, Button> _buttons;
        private TouchedCard _finger;
        private StringWriter _console;
        private System.Random _random;
        private int _seed;
        private bool _isTurnEnding, _isSwept;

        public static IEnumerable<int> Seeds()
        {
            var asked = (Environment.GetEnvironmentVariable("JDG_FUZZ_SEEDS") ?? "").Split(':');
            return asked.Length == 2 && int.TryParse(asked[0], out var first) && int.TryParse(asked[1], out var count)
                ? Enumerable.Range(first, count)
                : new[] { 1, 2, 3, 4, 5 };
        }

        [SetUp]
        public void SetUp()
        {
            LogAssert.ignoreFailingMessages = true; // the scenes log errors of their own at start; in the duel OnLog fails the test
            foreach (var each in new IList[] { _actions, _faults }) each.Clear();
            _counts.Clear();
            _lastPlace.Clear();
            _belongsToOne.Clear();
            _triedThisTurn.Clear();
            _lateByATurn.Clear();
            _isTurnEnding = _isSwept = false;
        }

        [TearDown]
        public void TearDown()
        {
            _cleanUp.ForEach(action => action());
            _cleanUp.Clear();
            LogAssert.ignoreFailingMessages = false;
            Time.captureDeltaTime = 0f;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator test_RandomDuel_KeepsItsInvariants_UntilItsEnd([ValueSource(nameof(Seeds))] int seed)
        {
            (_seed, _random) = (seed, new System.Random(seed));
            LogAssert.ignoreFailingMessages = true; // the runner has put it back since SetUp, and fails without the actions
            Debug.unityLogger.filterLogType = LogType.Warning; // the editor logs of a duel are many
            _cleanUp.Add(() => Debug.unityLogger.filterLogType = LogType.Log);
            var startedAt = Time.realtimeSinceStartup;

            yield return EnterDuel();

            var (seen, seenAt) = ("", 0);
            for (var action = 0; !IsOver(); action++)
            {
                if (action == MaxActions) Fail("the duel does not end");
                var moves = Moves();
                if (moves.Count == 0) Fail("nothing answers"); // Settle waited for it
                var before = Moment();
                var move = Pick(moves);
                _actions.Add($"{Where()} | {move.Name}");
                UnityEngine.Random.InitState(unchecked(seed * 10007 + action)); // the same shuffles for the same seed
                PressesCountNow();
                var fight = FightOf(move.Name);
                move.Act();
                yield return Settle();
                TellTheMoves();

                if (move.Name == NextPhase && Moment() == before && !IsOver() && !AnyScreenOpen()) Fail("\"Phase suivante\" passes nothing");
                Check();
                if (fight?.Invoke() is { } wrong) Fail(wrong);
                var state = Fingerprint();
                if (state != seen) (seen, seenAt) = (state, action);
                else if (action - seenAt > ActionsWithoutChange) Fail($"{ActionsWithoutChange} actions change nothing in the duel");
            }

            yield return CheckTheEnd();
            Debug.unityLogger.filterLogType = LogType.Log;
            Debug.Log($"[duel] seed {seed} ok in {Time.realtimeSinceStartup - startedAt:F0} s, {_actions.Count} actions, "
                      + string.Join(", ", _counts.Select(each => $"{each.Key} {each.Value}")));
        }

        // ------------------------------------------------------------------------------------------------------------
        // The invariants
        // ------------------------------------------------------------------------------------------------------------

        private void Check()
        {
            var thrown = _console.ToString();
            if (thrown.Length > 0) Fail("an ability threw: " + thrown);
            if (_faults.Count > 0) Fail(string.Join("\n", _faults));

            foreach (var (life, name) in new[] { (Life(_lifeOne), "one"), (Life(_lifeTwo), "two") })
                if (float.IsNaN(life) || life < 0f || life > MaxLife) Fail($"player {name} has {life} life points");

            foreach (var side in new[] { _one, _two })
            {
                var name = side == _one ? "one" : "two";
                var board = List(side, "InvocationCards").Cast<object>().ToList();
                if (board.Contains(null)) Fail($"player {name} has an empty invocation");
                if (board.Count > 4) Fail($"player {name} has {board.Count} invocations");
                if (List(side, "EffectCards").Count > 4) Fail($"player {name} has {List(side, "EffectCards").Count} effect cards");
                foreach (var card in board)
                {
                    foreach (var stat in new[] { "Attack", "Defense" })
                    {
                        var value = (float)Read(card, stat);
                        if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f) Fail($"{stat} of {TitleOf(card)} is {value}");
                    }
                    var isAway = _belongsToOne.TryGetValue(card, out var ofOne) && ofOne != (side == _one);
                    if (isAway != (bool)Read(card, "IsControlled")) Fail($"{TitleOf(card)} on the board of player {name}: IsControlled is {!isAway}");
                }
            }

            // A window may hold a card between two places until it is answered
            if (OpenWindows().Count > 0) return;
            var places = Places();
            foreach (var card in places.GroupBy(each => each.Card, ReferenceComparer.Instance).Where(card => card.Count() > 1))
                Fail($"{TitleOf(card.Key)} is in several places: {string.Join(", ", card.Select(each => each.Place))}");
            foreach (var (place, card) in places)
            {
                if (!_belongsToOne.ContainsKey(card)) Fail($"{TitleOf(card)} ({place}) is of neither deck");
                if (place.StartsWith("under", StringComparison.Ordinal)) Fail($"{TitleOf(card)} is still {place}");
            }
            var missing = _belongsToOne.Keys.Except(places.Select(each => each.Card), ReferenceComparer.Instance).ToList();
            if (missing.Count > 0) Fail("nowhere: " + string.Join(", ", missing.Select(TitleOf)));
            foreach (var (place, card) in places)
            {
                if (!new[] { "Deck", "HandCards", "YellowCards" }.Any(pile => place.StartsWith(pile, StringComparison.Ordinal))) continue;
                if (_belongsToOne[card] != place.EndsWith("one", StringComparison.Ordinal)) Fail($"{TitleOf(card)} is in {place}, and belongs to the other player");
                if (Has(card, "BaseAttack") && ((float)Read(card, "Attack") != (float)Read(card, "BaseAttack") || (float)Read(card, "Defense") != (float)Read(card, "BaseDefense")))
                    Fail($"{Described(card)} in {place}, printed {Read(card, "BaseAttack")}/{Read(card, "BaseDefense")}");
                if (Has(card, "BaseAttack")) CheckTheFamilies(card, null, null);
                foreach (var flag in new[] { "IsControlled", "IsAttackBlocked", "CancelEffect", "ArrivedBySpecialSummon", "CantBeAttack", "CanDirectAttack", "Aggro" })
                    if (Has(card, flag) && (bool)Read(card, flag)) Fail($"{TitleOf(card)} keeps {flag} in {place}");
            }

            if (AnyScreenOpen() || IsOver()) return; // a fight or a card being played may wait half done under a reaction
            CheckTheEffects();
            CheckTheStars();
            CheckTheTable();

            // Nothing gives or takes stars any more: the invocations have the ones that are printed
            var onBoard = new[] { _one, _two }.SelectMany(side => List(side, "InvocationCards").Cast<object>()).ToList();
            if (new[] { _one, _two }.All(side => List(side, "EffectCards").Count == 0 && Read(side, "FieldCard") == null)
                && onBoard.All(card => Read(card, "EquipmentCard") == null && ((ICollection)Read(card, "ModernAbilities")).Count == 0))
                foreach (var card in onBoard)
                    if ((float)Read(card, "Attack") != (float)Read(card, "BaseAttack") || (float)Read(card, "Defense") != (float)Read(card, "BaseDefense"))
                        Fail($"{Described(card)} on a bare board, printed {Read(card, "BaseAttack")}/{Read(card, "BaseDefense")}");

            if (((GameObject)Read(_menu, "handScreen")).activeInHierarchy)
            {
                var shown = HandCardsShown().Select(card => TitleOf(CardOf(card.transform)));
                var held = List(IsTurnOfPlayerOne() ? _one : _two, "HandCards").Cast<object>().Select(TitleOf);
                if (!shown.SequenceEqual(held)) Fail($"the open hand shows [{string.Join(", ", shown)}], the player holds [{string.Join(", ", held)}]");
            }

            if (Life(_lifeOne) <= 0f || Life(_lifeTwo) <= 0f) Fail("no life points left, and the duel goes on");
        }

        /// <summary>What an effect card does lasts as long as the card: no longer, and no less.</summary>
        private void CheckTheEffects()
        {
            bool Holds(object side, string name) => List(side, "EffectCards").Cast<object>()
                .Any(card => ((IEnumerable)Read(card, "EffectAbilityNames")).Cast<object>().Any(each => each.ToString() == name));
            foreach (var (side, other, status, name) in new[] { (_one, _two, _lifeOne, "one"), (_two, _one, _lifeTwo, "two") })
            {
                // The other way round is no fault: the card without shields stays until the next turn
                if ((int)Read(status, "NumberShield") > 0 && !Holds(side, "Add3ShieldsForUser")) Fail($"player {name} has {Read(status, "NumberShield")} shields, against the effect cards");
                if ((bool)Read(status, "BlockAttack") != Holds(other, "ManiabilitePourrieSkipAttackForOpponent")) Fail($"player {name}: BlockAttack is {Read(status, "BlockAttack")}, against the effect cards");
                foreach (var card in List(side, "InvocationCards")) CheckTheFamilies(card, side, other);
            }
        }

        /// <summary>The printed families, or what the field card and Convocation au lycée of its board make of them; none of it off the board.</summary>
        private void CheckTheFamilies(object card, object side, object other)
        {
            string Listed(object families) => string.Join(", ", ((IEnumerable)families ?? Array.Empty<object>()).Cast<object>());
            var expected = Listed(CallStatic(FindType("EffectCardRules"), "FamiliesOn", card, side, other));
            if (Listed(Read(card, "Families")) != expected) Fail($"{TitleOf(card)} has the families [{Listed(Read(card, "Families"))}], not [{expected}]");
        }

        /// <summary>The game says its bonuses can be worked out again at any time and end the same: a change shows a stale one.</summary>
        private void CheckTheStars()
        {
            string Stars(object card) => string.Join(" ", new[] { "Attack", "Defense", "FieldAttack", "FieldDefense", "AuraAttack", "AuraDefense", "CantBeAttack", "Aggro", "CanDirectAttack", "CancelEffect" }
                .Select(name => $"{name} {Read(card, name)}"));
            var effects = new[] { _one, _two }.SelectMany(side => List(side, "EffectCards").Cast<object>()).ToList();
            var board = new[] { _one, _two }.SelectMany(side => List(side, "InvocationCards").Cast<object>().Select(card => (Side: side, Card: card))).ToList();
            var before = board.Select(each => Stars(each.Card)).ToList();
            // Filtre dégueulasse FMV: no field card gives anything
            var isCancelled = (bool)CallStatic(FindType("EffectCardRules"), "FieldEffectsCancelled", _one, _two);
            foreach (var (side, card) in board)
            {
                foreach (var step in (IEnumerable)Read(card, "EffectSteps"))
                    if (!effects.Contains(Read(step, "Item1"))) Fail($"{TitleOf(card)} keeps {Read(step, "Item2")} of {TitleOf(Read(step, "Item1"))}, which left the board");
                Call(_executor, "TakeFieldBonusBack", card);
                if (!isCancelled && Read(side, "FieldCard") is { } field)
                    Call(_executor, "GiveFieldBonus", field, card, Enum.Parse(FindType("JDG.Domain.CardOwner"), side == _one ? "Player1" : "Player2"));
            }
            Call(_screen, "Recompute", _one, _two);
            for (var index = 0; index < board.Count; index++)
                if (Stars(board[index].Card) != before[index]) Fail($"stale stars on {TitleOf(board[index].Card)}: {before[index]}; worked out again: {Stars(board[index].Card)}");
        }

        /// <summary>
        /// The turn has just passed, after the cards that cannot stay have left and before the next draw: the duel would have
        /// ended if the pile of the player were empty.
        /// </summary>
        private void CheckTheTurnThatEnds(object changed)
        {
            _triedThisTurn.Clear();
            var ended = Read(changed, "NewPlayer").ToString() == "Player1" ? _two : _one;
            if (List(ended == _one ? _two : _one, "Deck").Count == 0) Count("turns begun with an empty pile");
            if (List(ended, "Deck").Count == 0) _faults.Add("a turn passes with an empty pile, and the duel goes on");

            _isTurnEnding = false;
            var lacking = CardsThatCannotStay();
            foreach (var _ in _lateByATurn.Except(lacking, ReferenceComparer.Instance)) Count("late cards gone or in order at the next end of turn");
            foreach (var card in lacking)
            {
                if (_isSwept) Note($"{TitleOf(card)} has just lost what it needs, and stays until the next sweep", _lateByATurn.Contains(card) ? "cards late again" : "cards late by a turn");
                else _faults.Add($"{TitleOf(card)} stays on the board of player {(List(_one, "InvocationCards").Contains(card) ? "one" : "two")} at the end of a turn, without what it needs"
                                 + (_lateByATurn.Contains(card) ? ", for the second time" : ""));
            }
            _isSwept = false; // a turn that ends without a sweep excuses nobody
            _lateByATurn.Clear();
            _lateByATurn.UnionWith(lacking);
        }

        /// <summary>
        /// The sweep of the end of a turn is done once every card has what it needs. What leaves after it in the same end of turn
        /// (Papy Grenier, an unpaid Convocation au lycée, a held card that goes home) counts at the next one:
        /// ACardThatNeededPapyGrenier_StaysAsLongAsBefore.
        /// </summary>
        private void WatchTheSweep()
        {
            if (_isTurnEnding && !_isSwept) _isSwept = CardsThatCannotStay().Count == 0;
        }

        private List<object> CardsThatCannotStay() => new[] { (Side: _one, Other: _two), (Side: _two, Other: _one) }
            .SelectMany(each => List(each.Side, "InvocationCards").Cast<object>().Where(card => (bool)CallStatic(_screen.GetType(), "CannotStay", each.Side, each.Other, card))).ToList();

        /// <summary>
        /// The stars and the cards an attack must cost, told before it and checked after it, with the card that really takes it.
        /// Null for what is no attack, and for Sandrine, who changes a fight by herself; a reaction changes it too.
        /// </summary>
        private Func<string> FightOf(string move)
        {
            var chosen = ((IEnumerable)Read(_selection, "SelectedCards")).Cast<object>().ToList();
            var isChoiceOfProtector = (bool)Read(_combat, "IsAttackPending") && move.EndsWith("OkButton", StringComparison.Ordinal);
            if ((move != "[Choisis ton adversaire] PositiveButton" && !isChoiceOfProtector) || chosen.Count != 1) return null;
            var (attacker, target) = (Read(_combat, "Attacker"), chosen[0]);
            var isDirect = TitleOf(target) == "Player";
            if (!isDirect && !isChoiceOfProtector)
            {
                // Granolax behind Starlight Unicorn, Patate behind a greater defense: with two or more, a window asks which, and the fight waits
                var protectors = ((IEnumerable)Call(_combat, "Protectors", target)).Cast<object>().ToList();
                if (protectors.Count > 1) return null;
                target = protectors.FirstOrDefault() ?? target;
            }
            if (new[] { attacker, target }.Any(card => TitleOf(card) == "Sandrine le porte-manteau extraterrestre")) return null;

            var (mine, theirs, myLife, theirLife) = IsTurnOfPlayerOne() ? (_one, _two, _lifeOne, _lifeTwo) : (_two, _one, _lifeTwo, _lifeOne);
            var (attack, defense) = ((float)Read(attacker, "Attack"), isDirect ? 0f : (float)Read(target, "Defense"));
            bool Wears(object card, string equipment) => TitleOf(Read(card, "EquipmentCard")) == equipment;
            bool IsImmune(object card) => Wears(card, "Hypno-boobs") || (TitleOf(card) == "Jean-Louis La Chaussette" && (bool)Read(card, "HasBonusEffect"));
            // Turbo Cradozaure leaves in the place of the card, and its player loses nothing; the two others save the card, and the stars of the defender only
            var (attackerIsSaved, targetIsSaved) = (Wears(attacker, "Turbo Cradozaure") && attack <= defense,
                !isDirect && (Wears(target, "Turbo Cradozaure") || IsImmune(target)) && attack >= defense);
            string Told(float lifeOfMine, float lifeOfTheirs, bool attackerStays, bool targetStays) =>
                $"life {lifeOfMine:F2} and {lifeOfTheirs:F2}, attacker {(attackerStays ? "stays" : "leaves")}, target {(targetStays ? "stays" : "leaves")}";
            var isStopped = isDirect && (int)Read(theirLife, "NumberShield") > 0;
            var expected = Told(Mathf.Max(0f, Life(myLife) - (isDirect || attackerIsSaved ? 0f : Mathf.Max(0f, defense - attack))),
                Mathf.Max(0f, Life(theirLife) - (isStopped || targetIsSaved ? 0f : Mathf.Max(0f, attack - defense))),
                isDirect || attack > defense || attackerIsSaved || IsImmune(attacker),
                isDirect || attack < defense || targetIsSaved);
            var reactions = _counts.TryGetValue("reactions", out var opened) ? opened : 0;
            var isBehind = isChoiceOfProtector || !ReferenceEquals(target, chosen[0]);
            var fight = $"{Described(attacker)} attacks {(isDirect ? "the player" : Described(target))}{(isBehind ? ", which protects another card" : "")}";
            return () =>
            {
                if ((AnyScreenOpen() && !IsOver()) || (_counts.TryGetValue("reactions", out var now) ? now : 0) != reactions) return null;
                Count("fights checked");
                if (isBehind) Count("fights of a protector");
                var found = Told(Life(myLife), Life(theirLife), List(mine, "InvocationCards").Contains(attacker), isDirect || List(theirs, "InvocationCards").Contains(target));
                return found == expected ? null : $"{fight}: {found}; expected: {expected}";
            };
        }

        /// <summary>What is drawn: the cards of the table where a finger finds them, the texts, and the side of the camera.</summary>
        private void CheckTheTable()
        {
            var board = Places().Where(each => !new[] { "Deck", "HandCards", "YellowCards", "held" }.Any(pile => each.Place.StartsWith(pile, StringComparison.Ordinal)))
                .Select(each => each.Card).ToList();
            var faceUp = _cardsOfTheTable.Where(display => !(bool)Read(display, "IsFaceHidden")).ToList();
            var wrong = faceUp.Select(display => Read(display, "Card")).Except(board, ReferenceComparer.Instance).Select(card => TitleOf(card) + " is face up and not on the board")
                .Concat(board.Except(faceUp.Select(display => Read(display, "Card")), ReferenceComparer.Instance).Select(card => TitleOf(card) + " is on the board and not face up")).ToList();
            if (wrong.Count > 0) Fail(string.Join(", ", wrong));

            Physics.SyncTransforms();
            foreach (var display in faceUp.Where(display => Read(Read(display, "Card"), "Type").ToString() != "Equipment")) // its invocation lies over it
            {
                var place = Camera.main.WorldToViewportPoint(display.transform.position);
                if (place.x < 0f || place.x > 1f || place.y < 0f || place.y > 1f) Fail($"{TitleOf(Read(display, "Card"))} is on the board and out of the screen");
                var ray = Camera.main.ViewportPointToRay(place);
                var touched = Physics.RaycastAll(ray).OrderBy(hit => hit.distance).Select(hit => hit.transform.GetComponent(FindType("PhysicalCardDisplay")))
                    .Where(hit => hit != null && !(bool)Read(hit, "IsFaceHidden")).OrderByDescending(hit => (int)Read(hit, "SortingOrder")).FirstOrDefault();
                if (touched != display) Fail($"a finger on {TitleOf(Read(display, "Card"))} touches {(touched == null ? "nothing" : TitleOf(Read(touched, "Card")))}");
            }

            Vector3 PlaceOf(object card) => faceUp.First(display => ReferenceEquals(Read(display, "Card"), card)).transform.position;
            foreach (var card in new[] { _one, _two }.SelectMany(side => List(side, "InvocationCards").Cast<object>()))
                if (Read(card, "EquipmentCard") is { } equipment && Vector3.Distance(PlaceOf(card), PlaceOf(equipment)) > 10f) // the next column is at 20
                    Fail($"{TitleOf(equipment)} is not drawn with {TitleOf(card)}, which wears it");

            var labels = Object.FindFirstObjectByType(FindType("RoundDisplayManager"));
            var lives = Object.FindFirstObjectByType(FindType("HealthUI"));
            foreach (var (view, text, expected) in new[]
                     {
                         ((object)labels, "playerText", Text(IsTurnOfPlayerOne() ? "PLAYER_ONE" : "PLAYER_TWO")),
                         (labels, "roundText", Text(Phase() == "Choose" ? "PHASE_CHOOSE" : "PHASE_ATTACK")),
                         (lives, "healthP1Text", $"{Life(_lifeOne)} / {MaxLife}".Replace('.', ',')),
                         (lives, "healthP2Text", $"{Life(_lifeTwo)} / {MaxLife}".Replace('.', ','))
                     })
            {
                var shown = (string)Read(Read(view, text), "text");
                if (Flat(shown.Trim()) != Flat(expected.Trim())) Fail($"{text} reads \"{shown}\", not \"{expected}\"");
            }
            if (Camera.main.transform.up.z > 0f != IsTurnOfPlayerOne()) Fail("the board is turned to the other player");
        }

        /// <summary>Writes under the action the cards that changed place, the hidden card of a draw included.</summary>
        private void TellTheMoves()
        {
            foreach (var (place, card) in Places())
            {
                if (_lastPlace.TryGetValue(card, out var last) && last != place) _actions[_actions.Count - 1] += $"\n      . {TitleOf(card)}: {last} -> {place}";
                _lastPlace[card] = place;
            }
        }

        /// <summary>Every card with the place it is in; the cards a waiting Contre card took out of the hand are "held".</summary>
        private List<(string Place, object Card)> Places()
        {
            var places = new List<(string, object)>();
            foreach (var side in new[] { _one, _two })
            {
                var name = side == _one ? " of player one" : " of player two";
                foreach (var pile in new[] { "Deck", "HandCards", "InvocationCards", "EffectCards", "YellowCards" })
                foreach (var card in List(side, pile))
                {
                    places.Add((pile + name, card));
                    if (card != null && Has(card, "EquipmentCard") && Read(card, "EquipmentCard") is { } equipment)
                        places.Add(((pile == "InvocationCards" ? "equipment of " : "under a card out of the board, ") + TitleOf(card) + name, equipment));
                }
                if (Read(side, "FieldCard") is { } field) places.Add(("field" + name, field));
            }
            foreach (var held in (IEnumerable)Read(_resolution, "_held"))
            {
                var play = Read(held, "Item1");
                var name = Read(play, "Owner").ToString() == "Player1" ? " of player one" : " of player two";
                places.Add(("held" + name, Read(play, "ContreCard")));
                places.AddRange(((IEnumerable)Read(held, "Item2")).Cast<object>().Select(card => ("held" + name, card)));
            }
            return places;
        }

        private IEnumerator CheckTheEnd()
        {
            // By the last life points, or at the end of a turn whose player has an empty pile: more life wins either way
            var (one, two) = (Life(_lifeOne), Life(_lifeTwo));
            var isByLife = one <= 0f || two <= 0f;
            if (!isByLife && List(IsTurnOfPlayerOne() ? _one : _two, "Deck").Count > 0) Fail("the duel ends with life points on both sides and cards in the pile");
            var expected = one == two ? Text("GAME_OVER_DRAW_MESSAGE")
                : string.Format(Text("GAME_OVER_WINNER_MESSAGE"), Text(one > two ? "PLAYER_ONE" : "PLAYER_TWO"));
            Count((isByLife ? "end by life, " : "end by empty pile, ") + expected);

            yield return Frames(FramesToAnswer);
            var said = OpenWindows().Select(Said).ToList();
            if (said.Count != 1 || Flat(said[0].Split('|').Last().Trim()) != Flat(expected.Trim()))
                Fail($"at the end the windows are [{string.Join("; ", said)}], not one \"{expected}\"");
            if (OverlayVisible() || PickerVisible()) Fail("a screen of a reaction covers the result");
            Check();

            var ok = OpenWindows().Single().GetComponentsInChildren<Button>().Single();
            if (!IsOnTop(ok)) Fail("Ok of the result cannot be pressed");
            Press(ok);
            var until = Time.realtimeSinceStartup + SceneTimeoutSeconds;
            while (SceneManager.GetActiveScene().name != "MainScreen" && Time.realtimeSinceStartup < until) yield return null;
            if (SceneManager.GetActiveScene().name != "MainScreen") Fail("Ok does not go back to the menu");
            if (_faults.Count > 0) Fail(string.Join("\n", _faults));
        }

        private void Fail(string what)
        {
            var sides = new[] { _one, _two }.Select(side => (side == _one ? "Player one: " : "Player two: ") + Life(side == _one ? _lifeOne : _lifeTwo) + " life points; "
                + string.Join("; ", Places().Where(each => each.Place.EndsWith(side == _one ? "one" : "two", StringComparison.Ordinal) && !each.Place.StartsWith("Deck", StringComparison.Ordinal))
                    .GroupBy(each => each.Place).Select(place => place.Key + ": " + string.Join(", ", place.Select(each => Described(each.Card))))));
            Assert.Fail($"[duel] seed {_seed}: {what}\n{Where()}, {_actions.Count} actions. Windows: [{string.Join("; ", OpenWindows().Select(Said))}]\n"
                        + string.Join("\n", sides) + "\nThe last actions:\n" + string.Join("\n", _actions.Skip(_actions.Count - LastActions)));
        }

        private string Described(object card) => card != null && Has(card, "Attack") ? $"{TitleOf(card)} {Read(card, "Attack")}/{Read(card, "Defense")}" : TitleOf(card);

        // ------------------------------------------------------------------------------------------------------------
        // The random player
        // ------------------------------------------------------------------------------------------------------------

        private const string NextPhase = "NextActionButton";
        private const string Back = "Back";

        private readonly struct Move
        {
            public readonly string Name;
            public readonly double Weight;
            public readonly Action Act;

            public Move(string name, double weight, Action act) => (Name, Weight, Act) = (name, weight, act);
        }

        private Move Pick(List<Move> moves)
        {
            var left = _random.NextDouble() * moves.Sum(move => move.Weight);
            foreach (var move in moves)
                if ((left -= move.Weight) < 0) return move;
            return moves.Last();
        }

        /// <summary>
        /// What a finger can do now, on the topmost layer only, in an order that does not change from a run to the other.
        /// The weights make the player play cards and attack more often than it looks around.
        /// </summary>
        private List<Move> Moves()
        {
            var moves = new List<Move>();
            if (PickerVisible())
            {
                foreach (var slot in ((IEnumerable)Read(_picker, "_spawnedSlots")).Cast<GameObject>())
                {
                    var card = slot.GetComponentInChildren(FindType("CardDisplay"));
                    moves.Add(new Move("picker: " + TitleOf(Read(card, "InGameCard")), 3, () => TapSlot(card.gameObject)));
                }
                AddButton(moves, "picker", (Button)Read(_picker, "cancelButton"), 1);
                AddBack(moves);
                return moves;
            }
            if (OverlayVisible())
            {
                foreach (var button in ((GameObject)Read(_prompt, "_overlay")).GetComponentsInChildren<Button>())
                    AddButton(moves, "reaction screen", button, button.name == "Primary" ? 4 : 1);
                AddBack(moves);
                return moves;
            }
            if (OpenWindows().LastOrDefault() is { } window)
            {
                AddMovesOfAWindow(moves, window);
                AddBack(moves);
                return moves;
            }
            if (Phase() is not ("Choose" or "Attack")) return moves;
            var isAttack = Phase() == "Attack";

            foreach (var (name, weight) in new[] { ("InHandButton", HandIsOpen() ? 1.0 : isAttack ? 0.3 : 5), ("PutCardButton", 8), ("DetailCardButton", 0.6),
                         (NextPhase, HandIsOpen() ? 0.8 : isAttack ? 1.5 : 2), ("AttackButton", 12), ("SpecialButton", 6) })
                AddButton(moves, "", _buttons[name], weight);

            var hand = HandCardsShown();
            foreach (var card in hand)
            {
                var shown = CardOf(card.transform);
                var isNew = !_triedThisTurn.Contains(shown);
                moves.Add(new Move("hand: " + TitleOf(shown), (isNew ? 8.0 : 0.5) / hand.Count, () =>
                {
                    _triedThisTurn.Add(shown);
                    Click(card.GetComponent(FindType("OnHover")));
                }));
            }
            if (HandIsOpen() || !TouchIsDetected()) return moves;

            foreach (var side in new[] { _one, _two })
            {
                var isMine = (side == _one) == IsTurnOfPlayerOne();
                foreach (var card in List(side, "InvocationCards")) AddTouch(moves, card, null, !isMine ? 0.1 : !isAttack ? 0.7 : (bool)Invoke(card, "CanAttack") ? 6 : 0.4);
                foreach (var card in List(side, "EffectCards")) AddTouch(moves, card, null, 0.05);
                var bin = List(side, "YellowCards");
                if (bin.Count > 0) AddTouch(moves, null, bin[bin.Count - 1], 0.1);
            }
            AddBack(moves);
            return moves;
        }

        private void AddBack(List<Move> moves) => moves.Add(new Move(Back, 0.1, () => Publish("BackButtonPressedEvent")));

        /// <summary>The cards still to choose first, then the button: most windows are answered in a few presses.</summary>
        private void AddMovesOfAWindow(List<Move> moves, Component window)
        {
            var said = Said(window).Split('|')[0].Trim();
            var cards = window.GetComponentsInChildren(FindType("OnHover"));
            var asked = cards.Length == 0 ? 0 : (bool)Read(_selection, "MultipleCardSelection") ? (int)Read(_selection, "MultipleSelectionLimit") : 1;
            var chosen = ((IEnumerable)Read(_selection, "SelectedCards")).Cast<object>().ToList();
            foreach (var card in cards)
            {
                var shown = CardOf(card);
                var weight = chosen.Contains(shown) ? 0.2 : chosen.Count < asked ? 8.0 : 0.5;
                moves.Add(new Move($"[{said}] card: {TitleOf(shown)}", weight / cards.Length, () => Click(card)));
            }
            foreach (var button in window.GetComponentsInChildren<Button>())
            {
                if (button.name == "PositiveButton" && (bool)Read(_loop, "_pauseMenuOpen")) continue; // it leaves the duel
                AddButton(moves, $"[{said}]", button, chosen.Count >= asked ? 4 : 0.6);
            }
        }

        private void AddButton(List<Move> moves, string where, Button button, double weight)
        {
            if (!button.isActiveAndEnabled || !button.interactable || !IsOnTop(button)) return;
            moves.Add(new Move((where + " " + button.name).Trim(), weight, () => Press(button)));
        }

        /// <summary>A short touch, or one in five times a long one, which shows the card until the finger is lifted.</summary>
        private void AddTouch(List<Move> moves, object card, object faceDown, double weight)
        {
            var name = card != null ? TitleOf(card) : "yellow bin";
            void Touch(bool isLong)
            {
                (_finger.Card, _finger.FaceDownCard) = (card, faceDown);
                Publish("TouchStartedEvent");
                if (isLong) Publish("LongTouchEvent");
                Publish("TouchEndedEvent");
                // The menu of the card opens under the finger; there is none here, and its place would be out of the screen
                ((GameObject)Read(_menu, "invocationMenu")).transform.position = new Vector3(Screen.width / 2f, Screen.height / 2f);
            }
            moves.Add(new Move("touch: " + name, weight, () => Touch(false)));
            if (card != null) moves.Add(new Move("long touch: " + name, weight / 20, () => Touch(true)));
        }

        /// <summary>Waits until something answers: a window, a reaction screen, or the board with its next phase button.</summary>
        private IEnumerator Settle()
        {
            yield return Frames(3);
            for (var frame = 0; !IsOver() && !SomethingAnswers(); frame++)
            {
                if (frame == FramesToAnswer)
                    Fail($"nothing answers: next phase button {(_buttons[NextPhase].isActiveAndEnabled ? "shown" : "hidden")}, "
                         + $"touch {(TouchIsDetected() ? "on" : "off")}, overlay {OverlayVisible()}, picker {PickerVisible()}, moves [{string.Join(", ", Moves().Select(move => move.Name))}]");
                yield return null;
            }
        }

        private bool SomethingAnswers()
        {
            var moves = Moves();
            if (AnyScreenOpen()) return moves.Any(move => move.Name != Back);
            if ((Life(_lifeOne) <= 0f || Life(_lifeTwo) <= 0f)) return false; // the end comes a frame after the last window
            return TouchIsDetected() && moves.Any(move => move.Name == NextPhase || (HandIsOpen() && move.Name is "InHandButton" or "DetailCardButton"));
        }

        private bool AnyScreenOpen() => PickerVisible() || OverlayVisible() || OpenWindows().Count > 0;

        /// <summary>The double tap rule counts real seconds, which the fast time does not make pass.</summary>
        private void PressesCountNow()
        {
            foreach (var each in new[] { _loop, _prompt, _picker }) ((FieldInfo)Member(each.GetType(), "_nextPressAllowedAt")).SetValue(each, 0f);
        }

        private static void Press(Button button) =>
            ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);

        private static void Click(Component card)
        {
            var place = Center((RectTransform)card.transform);
            ExecuteEvents.Execute(card.gameObject, new PointerEventData(EventSystem.current) { position = place, pressPosition = place }, ExecuteEvents.pointerClickHandler);
        }

        private static void TapSlot(GameObject card)
        {
            var finger = new PointerEventData(EventSystem.current);
            ExecuteEvents.Execute(card, finger, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(card, finger, ExecuteEvents.pointerUpHandler);
        }

        public class TouchedCard : DispatchProxy
        {
            public object Card, FaceDownCard;

            protected override object Invoke(MethodInfo method, object[] arguments) =>
                method.ReturnType == typeof(bool) ? false : method.Name == "GetTouchedFaceDownCard" ? FaceDownCard : Card;
        }

        /// <summary>The screen of the invocations, which tells that the sweep of the end of a turn starts.</summary>
        public class ToldScreen : DispatchProxy
        {
            public object Screen;
            public Action SweepStarts;

            protected override object Invoke(MethodInfo method, object[] arguments)
            {
                if (method.Name == "OnTurnEnd") SweepStarts();
                return method.Invoke(Screen, arguments);
            }
        }

        private static T Proxy<T>(string interfaceName) =>
            (T)typeof(DispatchProxy).GetMethods().Single(method => method.Name == "Create" && method.IsGenericMethodDefinition)
                .MakeGenericMethod(FindType(interfaceName), typeof(T)).Invoke(null, null);

        // ------------------------------------------------------------------------------------------------------------
        // What is on the screen
        // ------------------------------------------------------------------------------------------------------------

        private bool PickerVisible() => ((GameObject)Read(_picker, "panelRoot")).activeInHierarchy;

        private bool OverlayVisible() => (bool)Read(_prompt, "IsOverlayVisible");

        private bool HandIsOpen() => new[] { "handScreen", "detailCardPanel" }.Any(panel => ((GameObject)Read(_menu, panel)).activeInHierarchy);

        private List<GameObject> HandCardsShown() =>
            ((IEnumerable)Read(_hand, "CreatedCards")).Cast<GameObject>().Where(card => card != null && card.activeInHierarchy).ToList();

        private static object CardOf(Component shown) => Read(shown.GetComponent(FindType("CardDisplay")), "InGameCard");

        private bool TouchIsDetected() => !(bool)Read(_input, "isTouchDetectionDisabled");

        private bool IsOver() => Phase() == "GameOver";

        private string Phase() => Read(_state, "CurrentPhase").ToString();

        private bool IsTurnOfPlayerOne() => Read(_state, "CurrentPlayer").Equals(FindType("JDG.Domain.ValueObjects.PlayerId").GetProperty("Player1").GetValue(null));

        private string Moment() => $"{Read(_state, "TurnNumber")} {Read(_state, "CurrentPlayer")} {Phase()}";

        private string Where() => $"T{Read(_state, "TurnNumber")} P{(IsTurnOfPlayerOne() ? 1 : 2)} {Phase()} {Life(_lifeOne)}-{Life(_lifeTwo)}";

        private string Fingerprint() => Moment() + Life(_lifeOne) + "-" + Life(_lifeTwo) + string.Join(",", Places().GroupBy(each => each.Place).Select(place => place.Key + place.Count()));

        private static float Life(object status) => (float)Invoke(status, "GetCurrentHealth");

        /// <summary>The windows of the scene, the one on top last.</summary>
        private static List<Component> OpenWindows() =>
            Object.FindObjectsByType(FindType("OpenDialogWindow"), FindObjectsSortMode.None).Cast<Component>().OrderBy(window => window.transform.GetSiblingIndex()).ToList();

        /// <summary>"title | text" of a window.</summary>
        private static string Said(Component window)
        {
            string TextNamed(string name) => window.GetComponentsInChildren(FindType("TMPro.TMP_Text")).Where(text => text.name == name)
                .Select(text => (string)Read(text, "text")).FirstOrDefault() ?? "";
            return TextNamed("TitleText") + " | " + TextNamed("DescriptionText");
        }

        private string Text(string key)
        {
            var type = FindType("LocalizationKeys");
            return (string)_localization.GetType().GetMethod("GetLocalizedValue", new[] { type }).Invoke(_localization, new[] { Enum.Parse(type, key) });
        }

        private static Vector2 Center(RectTransform rect) => RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));

        private static bool IsOnTop(Component button)
        {
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = Center((RectTransform)button.transform) }, hits);
            return hits.Count > 0 && hits[0].gameObject.transform.IsChildOf(button.transform);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Entering the duel
        // ------------------------------------------------------------------------------------------------------------

        private IEnumerator EnterDuel()
        {
            Time.captureDeltaTime = 1f / 30f; // the waits count frames, not real seconds
            // Players who stay for another duel come from the menu that the last one went back to
            if (SceneManager.GetActiveScene().name != "MainScreen") yield return SceneManager.LoadSceneAsync("_preload", LoadSceneMode.Single);
            yield return WaitForStableScene("MainScreen");
            foreach (var label in new[] { "Jouer", "Deux joueurs" }) yield return ClickLabel(label);
            MixTheDecks();
            UnityEngine.Random.InitState(_seed);

            _console = new StringWriter();
            var console = Console.Error;
            Console.SetError(_console);
            _cleanUp.Add(() => Console.SetError(console));
            Application.logMessageReceived += OnLog;
            _cleanUp.Add(() => Application.logMessageReceived -= OnLog);

            yield return ClickLabel("Aléatoire");
            var until = Time.realtimeSinceStartup + SceneTimeoutSeconds;
            while (SceneManager.GetActiveScene().name != "Game" && Time.realtimeSinceStartup < until) yield return null;
            Assert.AreEqual("Game", SceneManager.GetActiveScene().name, "setup: the game did not open");
            yield return Frames(60); // the cards are dealt
            Bind();
            yield return Settle();
            Check();
        }

        /// <summary>
        /// "Aléatoire" takes 30 cards of the list of each player. Two seeds in three leave 30 in it: 8 Contre cards, 12 invocations,
        /// 3 equipments, 4 effect and 3 field cards, chosen by the seed; the third one leaves the whole list, as in the game.
        /// </summary>
        private void MixTheDecks()
        {
            var choice = Object.FindObjectsByType(FindType("CardChoice"), FindObjectsInactive.Include, FindObjectsSortMode.None).First();
            var decks = Read(choice, "_deckManagementService");
            void Reset() => decks.GetType().GetMethod("ResetDeckPools").Invoke(decks, null);
            Reset();
            _cleanUp.Add(Reset);
            if (_seed % 3 == 0) return;

            foreach (var name in new[] { "Deck1AllCards", "Deck2AllCards" })
            {
                var pool = (IList)Read(decks, name);
                var kept = new List<object>();
                foreach (var (kind, count) in new[] { ("Contre", 8), ("Invocation", 12), ("Equipment", 3), ("Effect", 4), ("Field", 3) })
                    kept.AddRange(pool.Cast<object>().Where(card => Read(card, "Type").ToString() == kind && !OutOfRandomDecks.Contains((string)Read(card, "Title")))
                        .OrderBy(card => (string)Read(card, "Title"), StringComparer.Ordinal).OrderBy(_ => _random.Next()).Take(count));
                Assert.AreEqual(DeckCards, kept.Count, "setup: cards of a deck");
                pool.Clear();
                foreach (var card in kept) pool.Add(card);
            }
        }

        // What CardChoice.FilterCards takes out: with fewer than 30 cards left the game would not start
        private static readonly string[] OutOfRandomDecks = { "Attaque de la tour Eiffel", "Blague interdite", "Un bon tuyau" };

        private void Bind()
        {
            _container = Read(Object.FindFirstObjectByType(FindType("GameSceneScope")), "Container");
            _bus = Resolve("JDG.Application.IEventBus");
            _state = Resolve("GameStateService");
            _localization = Resolve("ILocalizationService");
            _selection = Resolve("JDG.Application.Services.ICardSelectionService");
            _resolution = Resolve("ContreCardResolutionService");
            _combat = Resolve("JDG.Application.Services.ICombatService");
            _executor = Resolve("IAbilityExecutor");
            _screen = Resolve("IInvocationCardScreen");
            _cardsOfTheTable = Object.FindObjectsByType(FindType("PhysicalCardDisplay"), FindObjectsInactive.Include, FindObjectsSortMode.None).Cast<Component>()
                .Where(display => Read(display, "Card") != null).ToList();
            _loop = Object.FindFirstObjectByType(FindType("GameLoop"));
            _menu = Object.FindFirstObjectByType(FindType("InGameMenuScript"));
            _hand = Object.FindFirstObjectByType(FindType("HandCardDisplay"), FindObjectsInactive.Include);
            _input = Read(_loop, "_inputManager");
            _prompt = Object.FindFirstObjectByType(FindType("ContreReactionPromptPresenter"), FindObjectsInactive.Include);
            _picker = Object.FindFirstObjectByType(FindType("ContreCardPickerPresenter"), FindObjectsInactive.Include);
            var players = Object.FindObjectsByType(FindType("PlayerCards"), FindObjectsSortMode.None);
            _one = players.First(each => (bool)Read(each, "IsPlayerOne"));
            _two = players.First(each => !(bool)Read(each, "IsPlayerOne"));
            var lives = Object.FindObjectsByType(FindType("PlayerStatus"), FindObjectsSortMode.None);
            _lifeOne = lives.First(each => (bool)Read(each, "isP1"));
            _lifeTwo = lives.First(each => !(bool)Read(each, "isP1"));
            var buttons = Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            _buttons = new[] { "InHandButton", "PutCardButton", "DetailCardButton", NextPhase, "AttackButton", "SpecialButton" }
                .ToDictionary(name => name, name => buttons.First(button => button.name == name));

            _finger = Proxy<TouchedCard>("IRaycastService");
            FindType("GameLoop").GetField("_raycastService", AnyInstance).SetValue(_loop, _finger);
            var screen = Proxy<ToldScreen>("IInvocationCardScreen");
            screen.Screen = _screen;
            screen.SweepStarts = () =>
            {
                (_isTurnEnding, _isSwept) = (true, false);
                WatchTheSweep();
            };
            var turns = Read(_loop, "_turnService");
            turns.GetType().GetField("_invocationCardScreen", AnyInstance).SetValue(turns, screen);
            Listen("CardLocationChangedEvent", _ => WatchTheSweep());

            foreach (var (place, card) in Places()) _belongsToOne.Add(card, place.EndsWith("one", StringComparison.Ordinal));
            Assert.AreEqual((DeckCards, DeckCards), (_belongsToOne.Count(card => card.Value), _belongsToOne.Count(card => !card.Value)), "setup: cards of the decks");

            Listen("CardPlayedEvent", played => Note("put down: " + Read(played, "CardTitle"), "put " + Read(played, "CardType")));
            Listen("AttackExecutedEvent", attack => Note($"attack: {TitleOf(Read(attack, "Attacker"))} on {TitleOf(Read(attack, "Defender"))}", "attacks"));
            Listen("ContreReactionWindowOpenedEvent", opened => Note($"reaction of {Read(opened, "WaitingPlayer")}: {Read(opened, "Reason")}", "reactions"));
            Listen("ContreCardResolvedEvent", resolved =>
            {
                var title = TitleOf(Read(resolved, "ContreCard"));
                Note($"{title} of {Read(resolved, "Owner")}: executed {Read(resolved, "Executed")}, {Read(resolved, "Message")}", "Contre " + title);
                if (((string)Read(resolved, "Message") ?? "").Contains(" threw")) _faults.Add($"{title}: {Read(resolved, "Message")}");
            });
            Listen("PlayerTurnChangedEvent", CheckTheTurnThatEnds);
        }

        private void Note(string text, string count)
        {
            Count(count);
            if (_actions.Count > 0) _actions[_actions.Count - 1] += "\n      > " + text;
        }

        private void Count(string what) => _counts[what] = _counts.TryGetValue(what, out var count) ? count + 1 : 1;

        private void OnLog(string message, string stackTrace, LogType type)
        {
            // An ability that throws comes back as a failure, which is at most a warning
            if (type is LogType.Error or LogType.Exception or LogType.Assert || message.Contains("Error executing ability"))
                _faults.Add($"{type}: {message}\n{stackTrace}");
        }

        private void Listen(string name, Action<object> action) =>
            GetType().GetMethod(nameof(ListenTo), BindingFlags.NonPublic | BindingFlags.Instance)
                .MakeGenericMethod(FindType("JDG.Domain.Events." + name)).Invoke(this, new object[] { action });

        private void ListenTo<T>(Action<object> action) where T : struct
        {
            Action<T> handler = message => action(message);
            var subscription = (IDisposable)_bus.GetType().GetMethods().First(method => method.Name == "Subscribe" && method.IsGenericMethodDefinition)
                .MakeGenericMethod(typeof(T)).Invoke(_bus, new object[] { handler });
            _cleanUp.Add(subscription.Dispose);
        }

        private void Publish(string name)
        {
            var type = FindType("JDG.Domain.Events." + name);
            _bus.GetType().GetMethods().First(method => method.Name == "Publish" && method.IsGenericMethodDefinition)
                .MakeGenericMethod(type).Invoke(_bus, new[] { Activator.CreateInstance(type) });
        }

        // ------------------------------------------------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------------------------------------------------

        private sealed class ReferenceComparer : IEqualityComparer<object>
        {
            public static readonly ReferenceComparer Instance = new ReferenceComparer();
            bool IEqualityComparer<object>.Equals(object one, object other) => ReferenceEquals(one, other);
            int IEqualityComparer<object>.GetHashCode(object each) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(each);
        }

        private static MemberInfo Member(Type type, string name)
        {
            if (Members.TryGetValue((type, name), out var known)) return known;
            MemberInfo found = null;
            for (var each = type; each != null && found == null; each = each.BaseType)
                found = (MemberInfo)each.GetField(name, AnyInstance | BindingFlags.DeclaredOnly) ?? each.GetProperty(name, AnyInstance | BindingFlags.DeclaredOnly);
            return Members[(type, name)] = found;
        }

        private static bool Has(object target, string name) => Member(target.GetType(), name) != null;

        private static object Read(object target, string name) => Member(target.GetType(), name) switch
        {
            FieldInfo field => field.GetValue(target),
            PropertyInfo property => property.GetValue(target),
            _ => throw new MissingMemberException(target.GetType().Name, name)
        };

        private static object Call(object target, string name, params object[] arguments) =>
            target.GetType().GetMethods(AnyInstance).Single(method => method.Name == name && method.GetParameters().Length == arguments.Length).Invoke(target, arguments);

        private static object CallStatic(Type type, string name, params object[] arguments) =>
            type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).Single(method => method.Name == name && method.GetParameters().Length == arguments.Length).Invoke(null, arguments);

        private static object Invoke(object target, string name) => target.GetType().GetMethod(name, Type.EmptyTypes).Invoke(target, null);

        private static IList List(object side, string pile) => (IList)Read(side, pile);

        private static string TitleOf(object card) => card == null ? "" : Read(card, "Title") as string ?? "";

        private static string Flat(string text) =>
            new string(text.Normalize(System.Text.NormalizationForm.FormC).Select(letter => char.IsWhiteSpace(letter) ? ' ' : letter).ToArray());

        private object Resolve(string typeName)
        {
            var type = FindType(typeName);
            var resolve = _container.GetType().GetInterfaces().Concat(new[] { _container.GetType() })
                .SelectMany(each => each.GetMethods(AnyInstance))
                .FirstOrDefault(method => method.Name.EndsWith("Resolve", StringComparison.Ordinal)
                    && method.GetParameters().Length > 0 && method.GetParameters()[0].ParameterType == typeof(Type)
                    && method.GetParameters().Skip(1).All(parameter => parameter.IsOptional));
            if (resolve != null)
                return resolve.Invoke(_container, resolve.GetParameters().Select(p => p.IsOptional ? Type.Missing : type).ToArray());

            return FindType("VContainer.ObjectResolverExtensions").GetMethods()
                .First(method => method.Name == "Resolve" && method.IsGenericMethodDefinition && method.GetParameters().Length == 1)
                .MakeGenericMethod(type).Invoke(null, new[] { _container });
        }

        private static IEnumerator Frames(int count)
        {
            for (var frame = 0; frame < count; frame++) yield return null;
        }

        /// <summary>The menu may be loaded more than once: it is loaded when the same scene stays two seconds.</summary>
        private static IEnumerator WaitForStableScene(string name)
        {
            var until = Time.realtimeSinceStartup + SceneTimeoutSeconds;
            var (handle, stableSince) = (SceneManager.GetActiveScene().handle, Time.realtimeSinceStartup);
            while (Time.realtimeSinceStartup < until)
            {
                var scene = SceneManager.GetActiveScene();
                if (scene.name != name || scene.handle != handle) (handle, stableSince) = (scene.handle, Time.realtimeSinceStartup);
                else if (Time.realtimeSinceStartup - stableSince > 2f) yield break;
                yield return null;
            }
            Assert.Fail($"setup: {name} did not open");
        }

        private static IEnumerator ClickLabel(string label)
        {
            Button button = null;
            for (var until = Time.realtimeSinceStartup + 5f; button == null && Time.realtimeSinceStartup < until;)
            {
                button = Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
                    .FirstOrDefault(each => each.isActiveAndEnabled && each.GetComponentsInChildren<Graphic>()
                        .Any(graphic => (graphic.GetType().GetProperty("text")?.GetValue(graphic) as string)?.Trim() == label));
                if (button == null) yield return null;
            }
            Assert.IsNotNull(button, $"setup: no button {label}");
            button.onClick.Invoke();
            yield return Frames(30);
        }

        private static Type FindType(string name)
        {
            if (Types.TryGetValue(name, out var known)) return known;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException error)
                {
                    types = error.Types.Where(type => type != null).ToArray();
                }

                var found = types.FirstOrDefault(type => type.FullName == name || type.Name == name);
                if (found != null) return Types[name] = found;
            }

            return null;
        }
    }
}
