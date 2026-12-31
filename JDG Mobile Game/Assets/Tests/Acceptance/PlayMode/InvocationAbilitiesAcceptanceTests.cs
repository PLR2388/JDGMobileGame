using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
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
    /// F60: the abilities of the invocations act. The game is entered through its menu (two players, random decks), the
    /// cards are put on the board the way the game puts them (the card factory and the card placement service of the
    /// scene), an attack is the one the combat service of the scene handles, and "Action spéciale" is touched and pressed
    /// as a player does (the touch method of the game loop, then the button of the scene). Game types are reached by
    /// reflection, by type name, so that this file compiles before the feature exists.
    /// </summary>
    [TestFixture]
    public class InvocationAbilitiesAcceptanceTests
    {
        private const float SceneTimeoutSeconds = 30f;
        private const float WindowTimeoutSeconds = 10f;
        private const float QuestionTimeoutSeconds = 5f;
        private const float SettleSeconds = 3f;
        private const int MaxNextRoundPresses = 4;
        private const int MaxTurnPresses = 6;
        private const string PosePhase = "Phase de pose";
        private const string Fantome = "Fantôme De Japonaise";
        private const string BenzaieJeune = "Benzaie jeune";
        private const string Nounours = "Nounours";
        private const string ClicheRaciste = "Cliché Raciste";
        private const string Tentacules = "Tentacules";
        private const string Babs = "Babs";
        private const string CaptainUrssaf = "Captain URSSAF";
        private const string Proprietaire = "Propriétaire De Fistiland";
        private const string Fisti = "Fisti";
        private const string Sangoku = "Sangoku";
        private const string Patate = "Patate";
        private const string JeuPourri = "Jeu pourri";
        private const string JeanLouis = "Jean-Louis La Chaussette";
        private const string Sandrine = "Sandrine le porte-manteau extraterrestre";
        private const string JeanMarc = "Jean-Marc Soul";
        private const string QuestionNounours = "Veux-tu chercher directement Nounours dans ta pioche ?";
        private const string QuestionTentacules = "Veux-tu invoquer directement Tentacules ?";
        private const string QuestionTransfer = "Veux-tu transférer tes points d'ATQ et de DEF à une carte de la même famille ?";
        private const BindingFlags AnyInstance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        /// <summary>What the scene gives, found once the game is entered.</summary>
        private sealed class Game
        {
            public object Container;
            public Type FactoryType, PlacementType, CombatType, PoolType;
            public object Factory, Placement, Combat, Pool, State, Loop;
            public object PlayerOne, PlayerTwo, StatusOne, StatusTwo, OwnerOne, OwnerTwo;
            public Transform Canvas;
            public Object[] Assets;
        }

        private Game _game;
        private bool _clicked;
        private bool _turnReached;
        private object _card;
        private Component _window;
        private List<Component> _questions = new List<Component>();

        [SetUp]
        public void SetUp()
        {
            // Only the state of the game is judged: the noise the legacy code logs is not what these tests are about.
            LogAssert.ignoreFailingMessages = true;
            _game = null;
            _card = null;
            _window = null;
            _questions = new List<Component>();
        }

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;  // a set-up that failed may have left the fast time on
            LogAssert.ignoreFailingMessages = false;
        }

        // ------------------------------------------------------------------------------------------------------------
        // F60.1
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f60_1_BenzaieJeune_BringsNounoursFromThePileToTheHand()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                var nounours = NewPileCard(Nounours, failures);
                yield return Frames(2);

                yield return PutDownAndAsk(BenzaieJeune, QuestionNounours, failures);
                if (_questions.Count > 0)
                {
                    yield return AnswerYes(BenzaieJeune, QuestionNounours, failures);
                    if (nounours != null) yield return WaitUntil(() => ListOf(_game.PlayerOne, "HandCards").Contains(nounours), SettleSeconds);
                }

                if (nounours != null)
                {
                    CheckHolds("HandCards", "hand", true, nounours, true, failures);
                    CheckPile(Nounours, true, false, failures);
                }
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f60_1_ClicheRaciste_PutsTentaculesFromThePileOnTheBoard()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                var tentacules = NewPileCard(Tentacules, failures);
                yield return Frames(2);

                yield return PutDownAndAsk(ClicheRaciste, QuestionTentacules, failures);
                var cliche = _card;
                if (_questions.Count > 0)
                {
                    yield return AnswerYes(ClicheRaciste, QuestionTentacules, failures);
                    if (tentacules != null) yield return WaitUntil(() => ListOf(_game.PlayerOne, "InvocationCards").Contains(tentacules), SettleSeconds);
                }

                if (tentacules != null) CheckHolds("InvocationCards", "invocations", true, tentacules, true, failures);
                if (cliche != null) CheckHolds("InvocationCards", "invocations", true, cliche, true, failures);
                CheckPile(Tentacules, true, false, failures);
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F60.2
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(240000)]
        public IEnumerator test_f60_2_Babs_GivesHalfAStarToEachOtherComics_AsTheBoardChanges()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation(Babs, failures);
                var babs = _card;
                yield return PutInvocation(CaptainUrssaf, failures);
                var captain = _card;
                if (captain != null) CheckStat("Babs, then Captain URSSAF", captain, "attack", 3.5f, failures);
                if (babs != null) CheckStat("Babs, then Captain URSSAF", babs, "attack", 1f, failures);

                if (babs != null)
                {
                    yield return InvocationLeaves(babs, true);
                    if (captain != null) CheckStat("Babs left", captain, "attack", 3f, failures);
                }

                if (captain != null) yield return InvocationLeaves(captain, true);

                yield return PutInvocation(CaptainUrssaf, failures);
                var second = _card;
                yield return PutInvocation(Babs, failures);
                if (second != null && _card != null) CheckStat("Captain URSSAF, then Babs", second, "attack", 3.5f, failures);
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f60_2_ProprietaireDeFistiland_CountsEachOtherFistiland()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation(Proprietaire, failures);
                var owner = _card;
                if (owner != null) CheckStat("Propriétaire De Fistiland alone", owner, "attack", 2f, failures);

                yield return PutInvocation(Fisti, failures);
                var first = _card;
                if (owner != null && first != null) CheckStat("with one Fisti", owner, "attack", 3f, failures);

                yield return PutInvocation(Fisti, failures);
                var second = _card;
                if (owner != null && second != null) CheckStat("with two Fisti", owner, "attack", 4f, failures);

                if (first != null)
                {
                    yield return InvocationLeaves(first, true);
                    if (owner != null) CheckStat("one Fisti left", owner, "attack", 3f, failures);
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F60.3
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f60_3_Patate_HidesBehindAGreaterDefense()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                var patate = NewCard("Invocation", Patate, false, failures, false);
                var jeuPourri = NewCard("Invocation", JeuPourri, false, failures, false);
                PutOnSide(patate, false);
                PutOnSide(jeuPourri, false);
                yield return Frames(2);

                yield return PutInvocation(Fantome, failures);
                var fantome = _card;
                if (fantome != null && patate != null)
                {
                    yield return Attack(fantome, patate);
                    yield return WaitUntil(() => !ListOf(_game.PlayerOne, "InvocationCards").Contains(fantome), SettleSeconds);
                    yield return Frames(3);
                }

                if (patate != null) CheckHolds("InvocationCards", "invocations", false, patate, true, failures);
                if (jeuPourri != null) CheckHolds("InvocationCards", "invocations", false, jeuPourri, true, failures);
                if (fantome != null) CheckHolds("YellowCards", "yellow bin", true, fantome, true, failures);
                CheckLife("after the attack", true, 29.5f, failures);
                CheckLife("after the attack", false, 30f, failures);
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f60_3_JeanLouisLaChaussette_CannotBeAttackedNorDestroyed()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                var jeanLouis = NewCard("Invocation", JeanLouis, false, failures, false);
                PutOnSide(jeanLouis, false);
                yield return Frames(2);

                yield return PutInvocation(Fantome, failures);
                var fantome = _card;
                if (fantome != null && jeanLouis != null)
                {
                    SetCombat("Attacker", fantome);
                    var targets = BuildTargets(failures);
                    if (targets.Any(target => ReferenceEquals(target, jeanLouis))) failures.Add($"{JeanLouis}: offered as a target");

                    yield return Attack(fantome, jeanLouis);
                    yield return Frames(5);
                }

                if (jeanLouis != null) CheckHolds("InvocationCards", "invocations", false, jeanLouis, true, failures);
                CheckLife("after the attack", false, 30f, failures);
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F60.4
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f60_4_Sandrine_TakesItsAttackerToTheYellowBin()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                var sandrine = NewCard("Invocation", Sandrine, false, failures, false);
                PutOnSide(sandrine, false);
                yield return Frames(2);

                yield return PutInvocation(Fantome, failures);
                var fantome = _card;
                if (fantome != null && sandrine != null)
                {
                    yield return Attack(fantome, sandrine);
                    yield return WaitUntil(() => !ListOf(_game.PlayerTwo, "InvocationCards").Contains(sandrine), SettleSeconds);
                    yield return Frames(4);
                }

                if (sandrine != null) CheckHolds("YellowCards", "yellow bin", false, sandrine, true, failures);
                if (fantome != null)
                {
                    CheckHolds("YellowCards", "yellow bin", true, fantome, true, failures);
                    CheckHolds("InvocationCards", "invocations", true, fantome, false, failures);
                }

                CheckLife("after the attack", false, 28f, failures);
            }

            FailIfAny(failures);
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator test_f60_4_JeanMarcSoul_ComesBackToTheHandOfItsOwner()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                var jeanMarc = NewCard("Invocation", JeanMarc, false, failures, false);
                PutOnSide(jeanMarc, false);
                yield return Frames(2);

                yield return PutInvocation(Fantome, failures);
                var fantome = _card;
                if (fantome != null && jeanMarc != null)
                {
                    yield return Attack(fantome, jeanMarc);
                    yield return WaitUntil(() => ListOf(_game.PlayerTwo, "HandCards").Contains(jeanMarc), SettleSeconds);
                    yield return Frames(2);
                }

                if (jeanMarc != null)
                {
                    CheckHolds("HandCards", "hand", false, jeanMarc, true, failures);
                    CheckHolds("YellowCards", "yellow bin", false, jeanMarc, false, failures);
                    CheckHolds("InvocationCards", "invocations", false, jeanMarc, false, failures);
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // F60.5
        // ------------------------------------------------------------------------------------------------------------

        [UnityTest, Timeout(240000)]
        public IEnumerator test_f60_5_Sangoku_GivesItsStarsThroughActionSpeciale()
        {
            var failures = new List<string>();
            yield return EnterGame(failures);
            if (_game != null)
            {
                yield return PutInvocation(Fisti, failures, true);
                var fisti = _card;
                yield return PutInvocation(Sangoku, failures, true);
                var sangoku = _card;
                if (fisti != null && sangoku != null)
                {
                    // Fisti has no action: the button stays hidden.
                    yield return Touch(fisti, failures);
                    CheckSpecialButton(Fisti, false, failures);

                    // Sangoku has one, and another invocation of its family is on its side: the button is offered.
                    yield return Touch(sangoku, failures);
                    CheckSpecialButton(Sangoku, true, failures);
                    PressSpecialButton();
                    yield return Frames(2);

                    yield return WaitForQuestions(QuestionTransfer);
                    if (_questions.Count == 0)
                    {
                        failures.Add($"{Sangoku}: no question \"{QuestionTransfer}\"");
                    }
                    else
                    {
                        yield return AnswerYes(Sangoku, QuestionTransfer, failures);
                        yield return WaitForWindow(Sangoku, failures);
                        if (_window != null)
                        {
                            CheckWindow(Sangoku, new List<string> { Fisti }, failures);
                            yield return Choose(Sangoku, Fisti, failures);
                            yield return WaitForQuestions("Combien d'étoiles d'ATQ donner à Fisti ? Il en reste 2.");
                            CheckButtonsSideBySide("Combien d'étoiles d'ATQ donner à Fisti ? Il en reste 2.", 3, failures);
                            yield return AnswerStars(Sangoku, "Combien d'étoiles d'ATQ donner à Fisti ? Il en reste 2.", "1", failures);
                            yield return AnswerStars(Sangoku, "Combien d'étoiles de DEF donner à Fisti ? Il en reste 2.", "0", failures);
                        }
                    }

                    CheckStat("Sangoku gave one star", fisti, "attack", 3.5f, failures);
                    CheckStat("Sangoku gave one star", fisti, "defence", 2.5f, failures);
                    CheckStat("Sangoku gave one star", sangoku, "attack", 1f, failures);
                    CheckStat("Sangoku gave one star", sangoku, "defence", 2f, failures);

                    // The rest can be given in another go.
                    yield return Touch(sangoku, failures);
                    CheckSpecialButton(Sangoku, true, failures);
                    PressSpecialButton();
                    yield return WaitForQuestions(QuestionTransfer);
                    yield return AnswerYes(Sangoku, QuestionTransfer, failures);
                    yield return WaitForWindow(Sangoku, failures);
                    if (_window != null) yield return Choose(Sangoku, Fisti, failures);
                    yield return AnswerStars(Sangoku, "Combien d'étoiles d'ATQ donner à Fisti ? Il en reste 1.", "1", failures);
                    yield return AnswerStars(Sangoku, "Combien d'étoiles de DEF donner à Fisti ? Il en reste 2.", "2", failures);

                    yield return WaitUntil(() => Mathf.Approximately(StatOf(fisti, "GetCurrentAttack"), 4.5f), SettleSeconds);
                    CheckStat("Sangoku gave its stars", fisti, "attack", 4.5f, failures);
                    CheckStat("Sangoku gave its stars", fisti, "defence", 4.5f, failures);
                    CheckStat("Sangoku gave its stars", sangoku, "attack", 0f, failures);
                    CheckStat("Sangoku gave its stars", sangoku, "defence", 0f, failures);

                    // The stars given are cancelled when Sangoku is destroyed.
                    yield return InvocationLeaves(sangoku, true);
                    yield return WaitUntil(() => Mathf.Approximately(StatOf(fisti, "GetCurrentAttack"), 2.5f), SettleSeconds);
                    CheckStat("Sangoku left", fisti, "attack", 2.5f, failures);
                    CheckStat("Sangoku left", fisti, "defence", 2.5f, failures);
                }
            }

            FailIfAny(failures);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Entering the game
        // ------------------------------------------------------------------------------------------------------------

        /// <summary>Enters Game as a player does and binds the services; _game stays null when that fails.</summary>
        private IEnumerator EnterGame(List<string> failures)
        {
            var previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;  // experiment: the waits of the set-up count frames, not real seconds
            try
            {
                _game = null;
                yield return SceneManager.LoadSceneAsync("_preload", LoadSceneMode.Single);  // goes to the menu by itself
                yield return WaitForScene("MainScreen");
                var entered = SceneManager.GetActiveScene().name == "MainScreen";
                foreach (var label in new[] { "Jouer", "Deux joueurs" })
                {
                    if (!entered) break;
                    yield return Click(label);
                    entered = _clicked;
                }

                if (entered)
                {
                    UnityEngine.Random.InitState(20261216);  // the same random decks at each run
                    yield return Click("Aléatoire");
                    entered = _clicked;
                }

                if (entered)
                {
                    yield return WaitForScene("Game");
                    entered = SceneManager.GetActiveScene().name == "Game";
                }

                if (!entered)
                {
                    failures.Add("Game: scene did not load");
                    yield break;
                }

                yield return new WaitForSeconds(3f);  // the cards are dealt

                var presses = 0;
                while (RoundText() != PosePhase && presses < MaxNextRoundPresses && PressNextRound())
                {
                    presses++;
                    yield return new WaitForSeconds(1f);
                }

                if (RoundText() != PosePhase)
                {
                    failures.Add($"Game: not in \"{PosePhase}\" after {MaxNextRoundPresses} presses");
                    yield break;
                }

                var game = new Game();
                if (!Bind(game, failures)) yield break;

                _game = game;
                if (!IsTurnOf(true))
                {
                    yield return GoToTurn(true, failures);
                    if (!_turnReached) _game = null;
                }
            }
            finally { Time.captureDeltaTime = previousDelta; }
        }

        private static bool Bind(Game game, List<string> failures)
        {
            var scopeType = FindType("GameSceneScope");
            var scope = scopeType == null ? null : Object.FindFirstObjectByType(scopeType);
            game.Container = scope == null ? null : scopeType.GetProperty("Container")?.GetValue(scope);
            if (game.Container == null)
            {
                failures.Add("Game: no GameSceneScope");
                return false;
            }

            try
            {
                game.FactoryType = FindType("ICardFactory");
                game.PlacementType = FindType("ICardPlacementService");
                game.CombatType = FindType("JDG.Application.Services.ICombatService");
                game.PoolType = FindType("ICardPoolService");
                game.Factory = Resolve(game.Container, game.FactoryType);
                game.Placement = Resolve(game.Container, game.PlacementType);
                game.Combat = Resolve(game.Container, game.CombatType);
                game.Pool = Resolve(game.Container, game.PoolType);
                game.State = Resolve(game.Container, FindType("GameStateService"));
                var ownerType = FindType("JDG.Domain.CardOwner");
                game.OwnerOne = Enum.Parse(ownerType, "Player1");
                game.OwnerTwo = Enum.Parse(ownerType, "Player2");
            }
            catch (Exception error) when (error is ArgumentException || error is NullReferenceException
                || error is InvalidOperationException || error is TargetInvocationException)
            {
                failures.Add($"Game: no GameSceneScope ({(error.InnerException ?? error).Message})");
                return false;
            }

            var loopType = FindType("GameLoop");
            game.Loop = loopType == null ? null : Object.FindFirstObjectByType(loopType);
            if (game.Loop == null)
            {
                failures.Add("Game: no GameLoop");
                return false;
            }

            var playerType = FindType("PlayerCards");
            var players = playerType == null ? new Object[0] : Object.FindObjectsByType(playerType, FindObjectsSortMode.None);
            game.PlayerOne = players.FirstOrDefault(each => (bool)playerType.GetProperty("IsPlayerOne").GetValue(each));
            game.PlayerTwo = players.FirstOrDefault(each => !(bool)playerType.GetProperty("IsPlayerOne").GetValue(each));
            var statusType = FindType("PlayerStatus");
            var statuses = statusType == null ? new Object[0] : Object.FindObjectsByType(statusType, FindObjectsSortMode.None);
            game.StatusOne = statuses.FirstOrDefault(each => (bool)statusType.GetField("isP1", AnyInstance).GetValue(each));
            game.StatusTwo = statuses.FirstOrDefault(each => !(bool)statusType.GetField("isP1", AnyInstance).GetValue(each));
            if (game.PlayerOne == null || game.PlayerTwo == null || game.StatusOne == null || game.StatusTwo == null)
            {
                failures.Add("Game: no GameSceneScope (the players of the scene were not found)");
                return false;
            }

            game.Assets = Resources.LoadAll<ScriptableObject>("Cards");
            game.Canvas = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                .FirstOrDefault(each => each.isActiveAndEnabled && each.isRootCanvas && each.renderMode == RenderMode.ScreenSpaceOverlay)?.transform;
            return true;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Board setup and gestures
        // ------------------------------------------------------------------------------------------------------------

        private object SideOf(bool playerOne) => playerOne ? _game.PlayerOne : _game.PlayerTwo;

        /// <summary>
        /// A new card of an asset for a side, in its hand when told so; null (and a failure) when it cannot be made.
        /// A card a choice window lists is taken from the deck when a twin of the same title is there (the card pool is
        /// made of the deck cards) and is then seen by the card pool the way a card of the game is.
        /// </summary>
        private object NewCard(string kind, string assetName, bool playerOne, List<string> failures, bool toHand, bool forWindow = false)
        {
            var asset = _game.Assets.FirstOrDefault(each => Named(each, assetName));
            if (asset == null)
            {
                failures.Add($"Cards: {assetName} not found by Resources.LoadAll(\"Cards\")");
                return null;
            }

            var created = Call(_game.FactoryType, _game.Factory, $"Create{kind}Card", asset, playerOne ? _game.OwnerOne : _game.OwnerTwo);
            if (created == null)
            {
                failures.Add($"{assetName}: not placed");
                return null;
            }

            var card = created;
            if (forWindow)
            {
                var deck = ListOf(SideOf(playerOne), "Deck");
                var title = TitleOf(created);
                var twin = deck.Cast<object>().FirstOrDefault(each => each != null && each.GetType() == created.GetType() && TitleOf(each) == title);
                if (twin != null)
                {
                    deck.Remove(twin);
                    card = twin;
                }

                ShowInPool(card);
            }

            if (toHand) ListOf(SideOf(playerOne), "HandCards").Add(card);
            return card;
        }

        /// <summary>Makes the pooled object of a card show this very card, so that a window lists it.</summary>
        private void ShowInPool(object card)
        {
            var pooled = Call(_game.PoolType, _game.Pool, "GetPooledObject", card) as GameObject;
            if (pooled == null)
            {
                Call(_game.PoolType, _game.Pool, "AddCardToPool", card);
                pooled = Call(_game.PoolType, _game.Pool, "GetPooledObject", card) as GameObject;
            }

            var displayType = FindType("CardDisplay");
            var display = pooled == null || displayType == null ? null : pooled.GetComponent(displayType);
            var property = display == null ? null : displayType.GetProperty("InGameCard");
            if (property != null && !ReferenceEquals(property.GetValue(display), card)) property.SetValue(display, card);
        }

        /// <summary>A new card on top of the pile of player one, the cards of that title the pile held taken out first.</summary>
        private object NewPileCard(string name, List<string> failures)
        {
            var deck = ListOf(_game.PlayerOne, "Deck");
            for (var index = deck.Count - 1; index >= 0; index--)
            {
                if (TitleOf(deck[index]) == name) deck.RemoveAt(index);
            }

            var card = NewCard("Invocation", name, true, failures, false);
            if (card != null) deck.Add(card);
            return card;
        }

        /// <summary>A card put on a side without being played: added to its invocations.</summary>
        private void PutOnSide(object card, bool playerOne)
        {
            if (card != null) ListOf(SideOf(playerOne), "InvocationCards").Add(card);
        }

        /// <summary>An invocation put down by player one, as the game puts it; _card is it, null when it was not placed.</summary>
        private IEnumerator PutInvocation(string name, List<string> failures, bool forWindow = false)
        {
            _card = null;
            var card = NewCard("Invocation", name, true, failures, true, forWindow);
            if (card == null) yield break;

            var result = Call(_game.PlacementType, _game.Placement, "PlaceInvocationCard", card, _game.Canvas);
            yield return Frames(2);
            if (!(result is true) && !ListOf(_game.PlayerOne, "InvocationCards").Contains(card))
            {
                failures.Add($"{name}: not placed");
                yield break;
            }

            if (forWindow) ShowInPool(card);
            _card = card;
        }

        /// <summary>An invocation leaves the board: out of the invocations of its side, into the yellow bin.</summary>
        private IEnumerator InvocationLeaves(object invocation, bool playerOne)
        {
            var side = SideOf(playerOne);
            ListOf(side, "InvocationCards").Remove(invocation);
            ListOf(side, "YellowCards").Add(invocation);
            yield return Frames(2);
        }

        /// <summary>The invocation is put down and its question is looked for; _card is the card, _questions the questions open.</summary>
        private IEnumerator PutDownAndAsk(string name, string question, List<string> failures)
        {
            _questions = new List<Component>();
            yield return PutInvocation(name, failures);
            if (_card == null) yield break;

            yield return WaitForQuestions(question);
            if (_questions.Count == 0) failures.Add($"{name} put down: no question \"{question}\"");
            else if (_questions.Count > 1) failures.Add($"{name} put down: {_questions.Count} questions \"{question}\", expected 1");
        }

        /// <summary>One attack, the way the combat service handles it.</summary>
        private IEnumerator Attack(object attacker, object target)
        {
            try
            {
                SetCombat("Attacker", attacker);
                SetCombat("Opponent", target);
                _game.CombatType.GetMethod("HandleAttack").Invoke(_game.Combat, null);
            }
            catch (TargetInvocationException raised)
            {
                Debug.LogWarning($"HandleAttack raised: {(raised.InnerException ?? raised).Message}");
            }

            yield return Frames(2);
        }

        private void SetCombat(string property, object card) =>
            _game.CombatType.GetProperty(property).SetValue(_game.Combat, card);

        private List<object> BuildTargets(List<string> failures)
        {
            try
            {
                var found = _game.CombatType.GetMethod("BuildValidTargets").Invoke(_game.Combat, null) as IEnumerable;
                return found == null ? new List<object>() : found.Cast<object>().ToList();
            }
            catch (TargetInvocationException raised)
            {
                failures.Add($"{JeanLouis}: targets not built ({(raised.InnerException ?? raised).Message})");
                return new List<object>();
            }
        }

        /// <summary>Touches an invocation of player one in the laying phase, as the game loop does.</summary>
        private IEnumerator Touch(object card, List<string> failures)
        {
            var method = _game.Loop.GetType().GetMethod("HandleSingleTouch", AnyInstance);
            try
            {
                method.Invoke(_game.Loop, new object[] { card, _game.OwnerOne, false });
            }
            catch (TargetInvocationException raised)
            {
                failures.Add($"{TitleOf(card)}: not touched ({(raised.InnerException ?? raised).Message})");
            }

            yield return Frames(2);
        }

        /// <summary>Presses "Action spéciale": the click of the button of the scene.</summary>
        private static void PressSpecialButton()
        {
            var button = SpecialButton();
            if (button == null) return;

            try
            {
                button.onClick.Invoke();
            }
            catch (Exception error)
            {
                Debug.LogWarning($"SpecialButton raised: {error.Message}");
            }
        }

        private static Button SpecialButton() =>
            Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(each => each.name == "SpecialButton");

        /// <summary>The button is shown and offered after a touch (expectedOffered) or hidden.</summary>
        private static void CheckSpecialButton(string card, bool expectedOffered, List<string> failures)
        {
            var button = SpecialButton();
            if (button == null)
            {
                if (!failures.Contains("Game: no SpecialButton")) failures.Add("Game: no SpecialButton");
                return;
            }

            var shown = button.gameObject.activeInHierarchy;
            if (expectedOffered)
            {
                if (!shown) failures.Add($"{card}: \"Action spéciale\" hidden, expected shown");
                else if (!button.interactable) failures.Add($"{card}: \"Action spéciale\" greyed, expected offered");
            }
            else if (shown)
            {
                failures.Add($"{card}: \"Action spéciale\" shown, expected hidden");
            }
        }

        /// <summary>Presses "Suivant" until it is the pose phase of player one; _turnReached tells whether it is.</summary>
        private IEnumerator GoToTurn(bool playerOne, List<string> failures)
        {
            _turnReached = false;
            var presses = 0;
            var attempts = 0;
            while (!(IsTurnOf(playerOne) && RoundText() == PosePhase) && presses < MaxTurnPresses && attempts < 3 * MaxTurnPresses)
            {
                attempts++;
                if (PressNextRound())
                {
                    presses++;
                    yield return new WaitForSeconds(1f);
                }
                else
                {
                    yield return new WaitForSeconds(0.5f);
                }
            }

            if (!IsTurnOf(playerOne))
            {
                failures.Add($"Game: turn of {Side(playerOne)} not reached after {MaxTurnPresses} presses");
                yield break;
            }

            var until = Time.realtimeSinceStartup + SceneTimeoutSeconds;
            while (RoundText() != PosePhase && Time.realtimeSinceStartup < until) yield return null;
            yield return Frames(2);
            _turnReached = RoundText() == PosePhase;
            if (!_turnReached) failures.Add($"Game: turn of {Side(playerOne)} not reached after {MaxTurnPresses} presses");
        }

        private bool IsTurnOf(bool playerOne)
        {
            var playerIdType = FindType("JDG.Domain.ValueObjects.PlayerId");
            var current = _game.State.GetType().GetProperty("CurrentPlayer").GetValue(_game.State);
            return current.Equals(playerIdType.GetProperty(playerOne ? "Player1" : "Player2").GetValue(null));
        }

        // ------------------------------------------------------------------------------------------------------------
        // Questions (message boxes)
        // ------------------------------------------------------------------------------------------------------------

        /// <summary>The active "DescriptionText" objects of the message boxes whose text is this one.</summary>
        private static List<Component> Questions(string text)
        {
            var textType = FindType("TMPro.TMP_Text");
            if (textType == null) return new List<Component>();

            var expected = Flat(text).Trim();
            return Object.FindObjectsByType(textType, FindObjectsInactive.Exclude, FindObjectsSortMode.None).OfType<Component>()
                .Where(each => each.name == "DescriptionText" && each.gameObject.activeInHierarchy
                    && Flat(textType.GetProperty("text").GetValue(each) as string ?? "").Trim() == expected)
                .ToList();
        }

        /// <summary>Waits for a question to open, then counts the ones open; _questions holds them.</summary>
        private IEnumerator WaitForQuestions(string text)
        {
            _questions = Questions(text);
            var until = Time.realtimeSinceStartup + QuestionTimeoutSeconds;
            while (_questions.Count == 0 && Time.realtimeSinceStartup < until)
            {
                yield return null;
                _questions = Questions(text);
            }

            if (_questions.Count > 0)
            {
                yield return Frames(2);
                _questions = Questions(text);
            }
        }

        private static void CheckButtonsSideBySide(string question, int count, List<string> failures)
        {
            var box = Questions(question).FirstOrDefault();
            var edges = box == null ? new List<Vector3[]>() : box.GetComponentInParent<Canvas>().GetComponentsInChildren<Button>()
                .Where(button => button.name.EndsWith("Button") && button.transform.parent == box.transform.parent)
                .Select(button =>
                {
                    var corners = new Vector3[4];
                    ((RectTransform)button.transform).GetWorldCorners(corners);
                    return corners;
                }).OrderBy(corners => corners[0].x).ToList();
            if (edges.Count != count) failures.Add($"\"{question}\": {edges.Count} buttons, expected {count}");
            for (var i = 1; i < edges.Count; i++)
            {
                var covered = edges[i - 1][2].x - edges[i][0].x;
                if (covered > 0.01f * (edges[i][2].x - edges[i][0].x)) failures.Add($"\"{question}\": button {i + 1} covers button {i}");
            }
        }

        /// <summary>How many stars to give: the button is the number, "2", "1" or "0" (the box takes no tap just after it opens).</summary>
        private IEnumerator AnswerStars(string label, string question, string number, List<string> failures)
        {
            yield return WaitForQuestions(question);
            yield return new WaitForSecondsRealtime(0.5f);
            var box = Questions(question).FirstOrDefault();
            var buttons = box == null ? new List<Button>() : box.GetComponentInParent<Canvas>().GetComponentsInChildren<Button>()
                .Where(button => button.GetComponentsInChildren(FindType("TMPro.TMP_Text"))
                    .Any(text => (string)text.GetType().GetProperty("text").GetValue(text) == number)).ToList();
            if (buttons.Count != 1)
            {
                failures.Add($"{label}: {buttons.Count} buttons \"{number}\" under \"{question}\"");
                yield break;
            }

            buttons[0].onClick.Invoke();
            yield return Frames(2);
        }

        /// <summary>Answers "Oui": the click of PositiveButton under the same message box as the question.</summary>
        private IEnumerator AnswerYes(string label, string question, List<string> failures)
        {
            var description = Questions(question).FirstOrDefault();
            Button yes = null;
            var parent = description == null ? null : description.transform.parent;
            for (var level = 0; level < 4 && parent != null && yes == null; level++, parent = parent.parent)
            {
                yes = parent.GetComponentsInChildren<Button>(true).FirstOrDefault(button => button.name == "PositiveButton");
            }

            if (yes == null)
            {
                failures.Add($"{label}: no button \"Oui\" under \"{question}\"");
                yield break;
            }

            yes.onClick.Invoke();
            yield return Frames(2);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Choice window
        // ------------------------------------------------------------------------------------------------------------

        private IEnumerator WaitForWindow(string card, List<string> failures)
        {
            _window = null;
            var until = Time.realtimeSinceStartup + WindowTimeoutSeconds;
            while (_window == null && Time.realtimeSinceStartup < until)
            {
                _window = FindWindow();
                if (_window == null) yield return null;
            }

            if (_window == null)
            {
                failures.Add($"{card}: no choice window opened");
                yield break;
            }

            yield return Frames(2);  // the cards of the window start (OnHover sets its state in Start)
        }

        private void CheckWindow(string card, List<string> expected, List<string> failures)
        {
            var found = Slots(_window).Select(slot => slot.Title).ToList();
            var sameCards = found.OrderBy(title => title, StringComparer.Ordinal).SequenceEqual(expected.OrderBy(title => title, StringComparer.Ordinal));
            if (!sameCards) failures.Add($"{card}: window lists [{string.Join(", ", found)}], expected [{string.Join(", ", expected)}]");
        }

        /// <summary>Taps the slot of the card titled so and presses OkButton of the window.</summary>
        private IEnumerator Choose(string card, string title, List<string> failures)
        {
            var window = _window;
            var slot = Slots(window).Where(each => each.Title == title).Select(each => each.Slot).FirstOrDefault();
            if (slot == null) yield break;  // CheckWindow told it

            ExecuteEvents.Execute<IPointerClickHandler>(slot, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
            yield return Frames(2);
            var ok = OkButtonOf(window);
            if (ok != null) ok.onClick.Invoke();
            yield return Frames(2);
            if (FindWindow() != null) failures.Add($"{card}: {title} could not be chosen (window still open after OK)");
        }

        /// <summary>The cards-window opened by CardSelector: a DisplayCards with an OkButton in its window.</summary>
        private static Component FindWindow()
        {
            var type = FindType("DisplayCards");
            if (type == null) return null;
            return Object.FindObjectsByType(type, FindObjectsSortMode.None).OfType<Component>()
                .FirstOrDefault(each => each.gameObject.activeInHierarchy && OkButtonOf(each) != null);
        }

        /// <summary>OkButton of the window around a DisplayCards (Container, then two levels up), null when there is none.</summary>
        private static Button OkButtonOf(Component displayCards)
        {
            var parent = displayCards == null ? null : displayCards.transform.parent;
            for (var level = 0; level < 3 && parent != null; level++, parent = parent.parent)
            {
                var ok = parent.GetComponentsInChildren<Button>(true).FirstOrDefault(button => button.name == "OkButton");
                if (ok != null) return ok;
            }

            return null;
        }

        private static List<(GameObject Slot, string Title)> Slots(Component displayCards)
        {
            var slots = new List<(GameObject, string)>();
            var displayType = FindType("CardDisplay");
            foreach (Transform child in displayCards.transform)
            {
                if (!child.gameObject.activeSelf) continue;
                var display = child.GetComponent(displayType);
                if (display == null) continue;
                slots.Add((child.gameObject, TitleOf(displayType.GetProperty("InGameCard").GetValue(display))));
            }

            return slots;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Checks
        // ------------------------------------------------------------------------------------------------------------

        private void CheckLife(string moment, bool playerOne, float expected, List<string> failures)
        {
            var status = playerOne ? _game.StatusOne : _game.StatusTwo;
            var found = (float)status.GetType().GetMethod("GetCurrentHealth").Invoke(status, null);
            if (!Mathf.Approximately(found, expected)) failures.Add($"{moment}: life of {Side(playerOne)} {Format(found)}, expected {Format(expected)}");
        }

        private static float StatOf(object invocation, string getter) => (float)invocation.GetType().GetMethod(getter).Invoke(invocation, null);

        private static void CheckStat(string moment, object invocation, string stat, float expected, List<string> failures)
        {
            var found = StatOf(invocation, stat == "attack" ? "GetCurrentAttack" : "GetCurrentDefense");
            if (!Mathf.Approximately(found, expected)) failures.Add($"{moment}: {TitleOf(invocation)}: {stat} {Format(found)}, expected {Format(expected)}");
        }

        /// <summary>The card is (or is not) in a list of a side: HandCards, InvocationCards or YellowCards.</summary>
        private void CheckHolds(string list, string area, bool playerOne, object card, bool expectedIn, List<string> failures)
        {
            var isIn = ListOf(SideOf(playerOne), list).Contains(card);
            var title = TitleOf(card);
            if (expectedIn && !isIn) failures.Add($"{title}: not in the {area} of {Side(playerOne)}");
            if (!expectedIn && isIn) failures.Add($"{title}: still in the {area} of {Side(playerOne)}");
        }

        /// <summary>A card of this title is (or is not) in the pile of a side.</summary>
        private void CheckPile(string title, bool playerOne, bool expectedIn, List<string> failures)
        {
            var isIn = ListOf(SideOf(playerOne), "Deck").Cast<object>().Any(each => TitleOf(each) == title);
            if (expectedIn && !isIn) failures.Add($"{title}: not in the pile of {Side(playerOne)}");
            if (!expectedIn && isIn) failures.Add($"{title}: still in the pile of {Side(playerOne)}");
        }

        private static void FailIfAny(List<string> failures)
        {
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        // ------------------------------------------------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------------------------------------------------

        private static IEnumerator Frames(int count)
        {
            for (var frame = 0; frame < count; frame++) yield return null;
        }

        /// <summary>Waits until the condition holds, at most this long; the checks that follow tell what did not happen.</summary>
        private static IEnumerator WaitUntil(Func<bool> condition, float seconds)
        {
            var until = Time.realtimeSinceStartup + seconds;
            while (!condition() && Time.realtimeSinceStartup < until) yield return null;
        }

        private static IEnumerator WaitForScene(string name)
        {
            var until = Time.realtimeSinceStartup + SceneTimeoutSeconds;
            while (SceneManager.GetActiveScene().name != name && Time.realtimeSinceStartup < until) yield return null;
            for (var frame = 0; frame < 30; frame++) yield return null;
        }

        /// <summary>Clicks the button that shows this label, as a tap does; _clicked tells whether there was one.</summary>
        private IEnumerator Click(string label)
        {
            var button = Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
                .FirstOrDefault(each => each.isActiveAndEnabled && each.GetComponentsInChildren<Graphic>()
                    .Any(graphic => (graphic.GetType().GetProperty("text")?.GetValue(graphic) as string)?.Trim() == label));
            _clicked = button != null;
            if (button == null) yield break;
            button.onClick.Invoke();
            yield return new WaitForSeconds(1f);
        }

        /// <summary>Presses the button of the scene that calls NextRound; false when there is none.</summary>
        private static bool PressNextRound()
        {
            var button = Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
                .FirstOrDefault(each => each.isActiveAndEnabled && each.interactable && Enumerable
                    .Range(0, each.onClick.GetPersistentEventCount())
                    .Any(index => each.onClick.GetPersistentMethodName(index) == "NextRound"));
            if (button == null) return false;
            button.onClick.Invoke();
            return true;
        }

        /// <summary>The text of the private roundText of RoundDisplayManager; empty when there is none.</summary>
        private static string RoundText()
        {
            var managerType = FindType("RoundDisplayManager");
            var manager = managerType == null ? null : Object.FindFirstObjectByType(managerType);
            var label = manager == null ? null : managerType.GetField("roundText", AnyInstance)?.GetValue(manager);
            return (label?.GetType().GetProperty("text")?.GetValue(label) as string)?.Trim() ?? "";
        }

        private static object Resolve(object container, Type type)
        {
            // Resolve(Type) of the container, with the optional key of the latest VContainer left out.
            var resolve = container.GetType().GetInterfaces().Concat(new[] { container.GetType() })
                .SelectMany(each => each.GetMethods(AnyInstance))
                .FirstOrDefault(method => method.Name.EndsWith("Resolve", StringComparison.Ordinal)
                    && method.GetParameters().Length > 0 && method.GetParameters()[0].ParameterType == typeof(Type)
                    && method.GetParameters().Skip(1).All(parameter => parameter.IsOptional));
            if (resolve != null)
            {
                var arguments = resolve.GetParameters().Select(parameter => parameter.IsOptional ? Type.Missing : type).ToArray();
                return resolve.Invoke(container, arguments);
            }

            // Otherwise the extension Resolve<T>(this IObjectResolver).
            var extension = FindType("VContainer.ObjectResolverExtensions").GetMethods()
                .First(method => method.Name == "Resolve" && method.IsGenericMethodDefinition && method.GetParameters().Length == 1);
            return extension.MakeGenericMethod(type).Invoke(null, new[] { container });
        }

        /// <summary>Calls a method of an interface on an object of the game; null when the call fails.</summary>
        private static object Call(Type interfaceType, object target, string method, params object[] arguments)
        {
            try
            {
                return interfaceType.GetMethod(method).Invoke(target, arguments);
            }
            catch (TargetInvocationException)
            {
                return null;
            }
        }

        /// <summary>A public collection field of PlayerCards (HandCards, Deck, InvocationCards, YellowCards).</summary>
        private static IList ListOf(object side, string field) => (IList)side.GetType().GetField(field).GetValue(side);

        private static string TitleOf(object card) => card == null ? "" : card.GetType().GetProperty("Title")?.GetValue(card) as string ?? "";

        private static string Side(bool playerOne) => playerOne ? "player one" : "player two";

        private static string Format(float value) => value.ToString(CultureInfo.InvariantCulture);

        private static bool Named(Object card, string name) => Flat(card.name) == Flat(name);

        /// <summary>Composed form, every kind of space (non-breaking ones too) read as a plain one.</summary>
        private static string Flat(string text) =>
            new string(text.Normalize(System.Text.NormalizationForm.FormC).Select(letter => char.IsWhiteSpace(letter) ? ' ' : letter).ToArray());

        private static Type FindType(string name)
        {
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
                if (found != null) return found;
            }

            return null;
        }
    }
}
