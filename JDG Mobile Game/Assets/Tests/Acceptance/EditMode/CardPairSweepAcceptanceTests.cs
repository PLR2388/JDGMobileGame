using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace JDG.Acceptance.EditMode
{
    /// <summary>
    /// F69.4: one test plays every ordered pair of two different cards of Assets/Resources/Cards (except Player) through the
    /// fixture JDG.CardRules.CardRuleGame (see CardRuleDriver) in EditMode: the first card is put down or played by player one,
    /// then the second, then, at the second turn of player one, an attack when one of the two can attack. For each pair it
    /// checks that nothing throws, that no invocation has a negative star, that the life stars of both players stay between
    /// 0 and 30 and that each card is in one place only. The whole sweep must end in at most 240 s (the EditMode run in under
    /// 300 s). Before the fixture exists the test fails with "CardRuleGame: type not found".
    /// </summary>
    [TestFixture]
    public class CardPairSweepAcceptanceTests
    {
        private const int MaxPairSeconds = 240;
        private const int MaxLines = 200;

        private CardRuleDriver _game;

        [OneTimeSetUp]
        public void OpenTheGame()
        {
            _game = CardRuleDriver.Open();
        }

        [OneTimeTearDown]
        public void CloseTheGame()
        {
            _game?.Dispose();
        }

        [SetUp]
        public void IgnoreLogs()
        {
            LogAssert.ignoreFailingMessages = true;
        }

        [Test, Timeout(300000)]
        public void EveryOrderedPairOfCards_KeepsTheGameWhole()
        {
            _game.Require();
            var titles = (string[])_game.Call("DeckCardTitles");
            var lines = new List<string>();
            var pairs = 0;
            var clock = Stopwatch.StartNew();
            foreach (var a in titles)
            {
                foreach (var b in titles)
                {
                    if (CardRuleDriver.SameTitle(a, b)) continue;
                    PlayPair(a, b, lines);
                    pairs++;
                }
            }

            clock.Stop();
            if (clock.Elapsed.TotalSeconds > MaxPairSeconds)
            {
                lines.Insert(0, $"pairs: {pairs} pairs in {clock.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s, at most {MaxPairSeconds} s");
            }

            if (lines.Count > MaxLines)
            {
                var more = lines.Count - MaxLines;
                lines = lines.Take(MaxLines).ToList();
                lines.Add($"… and {more} more");
            }

            if (lines.Count > 0) Assert.Fail(string.Join("\n", lines));
        }

        [Test]
        public void test_f69_4_the_deck_titles_name_every_card_asset_except_player()
        {
            _game.Require();
            var failures = new List<string>();
            var titles = (string[])_game.Call("DeckCardTitles");
            if (titles.Length < 150) failures.Add($"DeckCardTitles: {titles.Length} titles, expected one per card asset (at least 150)");
            if (CardRuleDriver.Has(titles, "Player")) failures.Add("DeckCardTitles: Player is listed, expected it left out");
            var repeated = titles.GroupBy(CardRuleDriver.Norm).Where(group => group.Count() > 1).Select(group => group.Key).ToArray();
            if (repeated.Length > 0) failures.Add($"DeckCardTitles: listed twice: {string.Join(", ", repeated)}");
            foreach (var card in new[] { "Jeu pourri", "Le Japon", "Squalala !", "Fantôme De Japonaise", "Tatouage goldé", "Turbo Cradozaure" })
            {
                if (!CardRuleDriver.Has(titles, card)) failures.Add($"DeckCardTitles: {card} is not listed");
            }

            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        [Test]
        public void test_f69_4_a_pair_is_played_and_checked_for_throws_stars_life_and_places()
        {
            _game.Require();
            var lines = new List<string>();
            PlayPair("Fantôme De Japonaise", "Le salami", lines);
            PlayPair("Jeu pourri", "Bon flic", lines);
            if (lines.Count > 0) Assert.Fail(string.Join("\n", lines));
        }

        [Test]
        public void test_f69_4_a_card_that_takes_more_stars_than_an_invocation_has_leaves_it_at_zero()
        {
            _game.Require();
            _game.BeginGame(new[] { "Bébé Terreur-Nocturne", "Tatouage goldé" }, new string[0]);
            _game.At("turn 1");
            _game.Put("Bébé Terreur-Nocturne");
            _game.Put("Tatouage goldé");
            var attack = _game.AttackOf(1, "Bébé Terreur-Nocturne");
            var defence = _game.DefenseOf(1, "Bébé Terreur-Nocturne");
            if (attack != 0f) _game.Add($"Bébé Terreur-Nocturne: attack {CardRuleDriver.Fmt(attack)}, expected 0");
            if (defence < 0f) _game.Add($"Bébé Terreur-Nocturne: defence {CardRuleDriver.Fmt(defence)}, expected 0 or more");
            var negative = (string[])_game.Call("NegativeStars");
            foreach (var line in negative) _game.Add(line);
            _game.Finish();
        }

        /// <summary>Plays one ordered pair and adds one line per fault, each starting with "a, then b: ".</summary>
        private void PlayPair(string a, string b, List<string> lines)
        {
            var pair = $"{a}, then {b}";
            try
            {
                _game.Call("Start", new[] { a, b }, new string[0]);
                foreach (var title in new[] { a, b })
                {
                    if ((bool)_game.Call("CanPutDown", title)) _game.Call("PutDown", title);
                }

                _game.Call("EndTurn");
                _game.Call("EndTurn");
                for (var i = 0; i < 6 && (string)_game.Read("Phase") != "Attack"; i++) _game.Call("NextPhase");
                foreach (var title in new[] { a, b })
                {
                    if (!(bool)_game.Call("CanAttack", title)) continue;
                    var targets = (string[])_game.Call("Targets", title);
                    if (targets.Length > 0) _game.Call("Attack", title, targets[0]);
                    break;
                }
            }
            catch (Exception error)
            {
                lines.Add($"{pair}: {error.GetType().Name}: {error.Message}");
            }

            try
            {
                foreach (var line in (string[])_game.Read("Errors")) lines.Add($"{pair}: {line}");
                foreach (var line in (string[])_game.Call("NegativeStars")) lines.Add($"{pair}: {line}");
                foreach (var player in new[] { 1, 2 })
                {
                    var life = Convert.ToSingle(_game.Call("Life", player));
                    if (!(life >= 0f && life <= 30f)) lines.Add($"{pair}: life of player {player} {CardRuleDriver.Fmt(life)}, outside 0 to 30");
                }

                foreach (var line in (string[])_game.Call("Misplaced")) lines.Add($"{pair}: {line}");
            }
            catch (Exception error)
            {
                lines.Add($"{pair}: {error.GetType().Name}: {error.Message}");
            }
        }
    }
}
