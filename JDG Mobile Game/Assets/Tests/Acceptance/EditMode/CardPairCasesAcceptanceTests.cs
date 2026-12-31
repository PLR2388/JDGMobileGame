using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace JDG.Acceptance.EditMode
{
    /// <summary>
    /// F69.3: each of the 54 cases of the group "pairs" of card-rule-cases.json (two cards that act on the same thing, copied
    /// beside this file with jdg-vendor) has a test named after its id, played through the fixture JDG.CardRules.CardRuleGame
    /// (see CardRuleDriver) in EditMode, with no scene. Each test plays what the case states, in the order of its cards, and
    /// checks the result it states; it reports all its faults in one assertion. Before the fixture exists every test fails
    /// with "CardRuleGame: type not found".
    /// </summary>
    [TestFixture]
    public class CardPairCasesAcceptanceTests
    {
        private const string Fantome = "Fantôme De Japonaise";
        private const string Urssaf = "Captain URSSAF";
        private const string JeuPourri = "Jeu pourri";
        private const string Salami = "Le salami";
        private const string Japon = "Le Japon";
        private const string Drooogue = "La drooogue !";
        private const string Player = "Player";
        private const int PairCases = 54;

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

        // ---- F69.3: each case of the group "pairs" has its test ---------------------------------------------------

        [Test]
        public void EveryCaseOfTheGroupPairs_HasItsTest()
        {
            var failures = new List<string>();
            _game.Require();
            var ids = _game.CaseIds("pairs", failures);
            if (ids != null) CheckTests(ids, failures);
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        [Test]
        public void test_f69_3_the_group_pairs_has_54_cases_and_a_test_named_after_each()
        {
            var failures = new List<string>();
            _game.Require();
            var ids = _game.CaseIds("pairs", failures);
            if (ids != null)
            {
                if (ids.Length != PairCases) failures.Add($"{CardRuleDriver.CasesFile}: pairs: {ids.Length} cases, expected {PairCases}");
                CheckTests(ids, failures);
            }

            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        private static void CheckTests(string[] ids, List<string> failures)
        {
            foreach (var id in ids)
            {
                var method = typeof(CardPairCasesAcceptanceTests).GetMethod(id, BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
                if (method == null || method.GetCustomAttributes(typeof(TestAttribute), false).Length == 0)
                {
                    failures.Add($"{CardRuleDriver.CasesFile}: pairs: {id} has no test");
                }
            }
        }

        // ---- shapes ---------------------------------------------------------------------------------------------------

        private CardRuleDriver Begin(string id)
        {
            _game.BeginCase(id);
            return _game;
        }

        /// <summary>Lets two turns pass, goes to the attack phase of the second turn of player one and attacks directly.</summary>
        private static void AttackAtTheSecondTurn(CardRuleDriver g, string attacker, float life)
        {
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn, attack phase");
            g.ToAttack();
            g.Attack(attacker, Player);
            g.ExpectLife(2, life);
        }

        /// <summary>An equipment and a field on Fantôme De Japonaise, in the order given, then the direct attack.</summary>
        private void EquipmentAndField(string id, bool equipmentFirst, string equipment, float life)
        {
            var g = Begin(id);
            g.At("turn 1");
            g.Put(Fantome);
            if (equipmentFirst)
            {
                g.Equip(equipment, 1, Fantome);
                g.Put(Japon);
            }
            else
            {
                g.Put(Japon);
                g.Equip(equipment, 1, Fantome);
            }

            AttackAtTheSecondTurn(g, Fantome, life);
            g.Finish();
        }

        /// <summary>Player one puts Squalala ! down at its second turn; the cards of player two are put down at its first.</summary>
        private CardRuleDriver PlayerTwoPutsDownThenSqualala(string id, params string[] playerTwoCards)
        {
            var g = Begin(id);
            g.At("turn of player 2");
            g.EndTurn();
            foreach (var card in playerTwoCards) g.Put(card);
            g.At("second turn of player 1");
            g.EndTurn();
            g.Put("Squalala !");
            return g;
        }

        /// <summary>Player one holds a card that cannot stay without Benzaie jeune; Squalala ! of player two sends Benzaie jeune away.</summary>
        private CardRuleDriver AlphaManLosesItsSupport(string id)
        {
            var g = Begin(id);
            g.At("turn 1");
            g.Put("Benzaie jeune");
            g.Put("Alpha Man");
            g.ExpectIn("invocations", 1, "Alpha Man");
            g.At("turn of player 2");
            g.EndTurn();
            g.Choose("Benzaie jeune");
            g.Put("Squalala !");
            g.ExpectOut("invocations", 1, "Benzaie jeune");
            return g;
        }

        /// <summary>
        /// Player one puts down Cliché Raciste, then Tentacules from the hand: brought by Cliché Raciste, it would have no
        /// bonus effect. Player two gets the cards given.
        /// </summary>
        private CardRuleDriver TauntOnTheBoard(string id)
        {
            var g = Begin(id);
            g.At("turn 1");
            g.Put("Cliché Raciste");
            g.Put("Tentacules");
            g.ExpectIn("invocations", 1, "Cliché Raciste");
            g.ExpectIn("invocations", 1, "Tentacules");
            g.At("turn of player 2");
            g.EndTurn();
            return g;
        }

        // ---- an equipment, a field or an aura next to another ----------------------------------------------------

        [Test]
        public void combo_equipment_and_field()
        {
            EquipmentAndField("combo_equipment_and_field", true, Salami, 24f);
        }

        [Test]
        public void combo_aura_and_equipment()
        {
            var g = Begin("combo_aura_and_equipment");
            g.At("turn 1");
            g.Put(Urssaf);
            g.Put("Babs");
            g.Equip(Salami, 1, Urssaf);
            AttackAtTheSecondTurn(g, Urssaf, 24.5f);
            g.Finish();
        }

        [Test]
        public void combo_multiplier_and_field()
        {
            EquipmentAndField("combo_multiplier_and_field", true, Drooogue, 18f);
        }

        [Test]
        public void combo_swap_and_equipment()
        {
            var g = Begin("combo_swap_and_equipment");
            g.At("turn 1");
            g.Put(Fantome);
            g.Equip(Salami, 1, Fantome);
            g.ExpectStars(1, Fantome, 5f, 2f);
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn");
            g.Put("Mauvais doublage");
            g.ExpectStars(1, Fantome, 2f, 5f);
            g.ToAttack();
            g.Attack(Fantome, Player);
            g.ExpectLife(2, 28f);
            g.Finish();
        }

        [Test]
        public void combo_field_destroyed()
        {
            var g = Begin("combo_field_destroyed");
            g.At("turn 1");
            g.Put(Fantome);
            g.Put(Japon);
            g.ExpectIn("field card", 1, Japon);
            g.Put("Incendie");
            g.ExpectOut("field card", 1, Japon);
            g.ExpectOut("invocations", 1, Fantome);
            g.ExpectLife(1, 22.5f);
            g.Finish();
        }

        [Test]
        public void combo_field_destroyed_other_family()
        {
            var g = Begin("combo_field_destroyed_other_family");
            g.At("turn 1");
            g.Put(Urssaf);
            g.Put(Japon);
            g.Put("Incendie");
            g.ExpectOut("field card", 1, Japon);
            g.ExpectIn("invocations", 1, Urssaf);
            g.Finish();
        }

        [Test]
        public void combo_field_without_family_destroyed()
        {
            var g = Begin("combo_field_without_family_destroyed");
            g.At("turn 1");
            g.Put(Urssaf);
            g.Put("Le grenier");
            g.ExpectIn("field card", 1, "Le grenier");
            g.Put("Incendie");
            g.ExpectOut("field card", 1, "Le grenier");
            g.ExpectOut("invocations", 1, Urssaf);
            g.Finish();
        }

        [Test]
        public void combo_equipment_destroyed()
        {
            var g = Begin("combo_equipment_destroyed");
            g.At("turn 1");
            g.Put(Fantome);
            g.Equip(Salami, 1, Fantome);
            g.Put("Pains aux raisins à la place des mains");
            g.ExpectEquipment(1, Fantome, null);
            AttackAtTheSecondTurn(g, Fantome, 27f);
            g.Finish();
        }

        [Test]
        public void combo_equipment_switched()
        {
            var g = Begin("combo_equipment_switched");
            g.At("turn 1");
            g.Put(Fantome);
            g.Equip(Salami, 1, Fantome);
            g.Equip("Petite culotte", 1, Fantome);
            g.ExpectEquipment(1, Fantome, "Petite culotte");
            AttackAtTheSecondTurn(g, Fantome, 27f);
            g.Finish();
        }

        // ---- protections ---------------------------------------------------------------------------------------------

        [Test]
        public void combo_protected_only_invocation()
        {
            var g = Begin("combo_protected_only_invocation");
            g.At("turn 1");
            g.Put(Fantome);
            g.Equip("Hypno-boobs", 1, Fantome);
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(Urssaf);
            g.ToAttack();
            g.ExpectTargets(Urssaf, true);
            g.ExpectLife(1, 30f);
            g.ExpectIn("invocations", 1, Fantome);
            g.Finish();
        }

        [Test]
        public void combo_protected_attacker_loses()
        {
            var g = Begin("combo_protected_attacker_loses");
            g.At("turn 1");
            g.Put(Fantome);
            g.Equip("Hypno-boobs", 1, Fantome);
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(JeuPourri);
            g.At("second turn of player 1");
            g.EndTurn();
            g.ToAttack();
            g.Attack(Fantome, JeuPourri);
            g.ExpectIn("invocations", 1, Fantome);
            g.ExpectLife(1, 29.5f);
            g.Finish();
        }

        [Test]
        public void combo_double_attack_after_kill()
        {
            var g = Begin("combo_double_attack_after_kill");
            g.At("turn 1");
            g.Put(Fantome);
            g.At("turn of player 2");
            g.EndTurn();
            g.Put("Archibald Von Grenier");
            g.At("second turn of player 1");
            g.EndTurn();
            g.Put("Petite portion de « riz »");
            g.ToAttack();
            g.At("first attack");
            g.Attack(Fantome, "Archibald Von Grenier");
            g.ExpectOut("invocations", 2, "Archibald Von Grenier");
            g.At("second attack");
            g.Attack(Fantome, Player);
            g.ExpectLife(2, 26f);
            g.Finish();
        }

        [Test]
        public void combo_protected_from_effect()
        {
            var g = PlayerTwoPutsDownThenSqualala("combo_protected_from_effect", JeuPourri, "Turbo Cradozaure");
            g.ExpectIn("invocations", 2, JeuPourri);
            g.ExpectEquipment(2, JeuPourri, null);
            g.ExpectIn("yellow bin", 2, "Turbo Cradozaure");
            g.Finish();
        }

        [Test]
        public void combo_effect_against_unattackable()
        {
            var g = PlayerTwoPutsDownThenSqualala("combo_effect_against_unattackable", JeuPourri, "Hypno-boobs");
            g.ExpectOut("invocations", 2, JeuPourri);
            g.Finish();
        }

        [Test]
        public void combo_effect_against_undestroyable()
        {
            var g = PlayerTwoPutsDownThenSqualala("combo_effect_against_undestroyable", "Jean-Louis La Chaussette");
            g.ExpectOut("invocations", 2, "Jean-Louis La Chaussette");
            g.Finish();
        }

        [Test]
        public void combo_protected_with_another_invocation()
        {
            var g = Begin("combo_protected_with_another_invocation");
            g.At("turn 1");
            g.Put(Fantome);
            g.Equip("Hypno-boobs", 1, Fantome);
            g.Put(JeuPourri);
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(Urssaf);
            g.ToAttack();
            g.ExpectTargets(Urssaf, true, JeuPourri);
            g.Finish();
        }

        [Test]
        public void combo_unattackable_only_invocation()
        {
            var g = Begin("combo_unattackable_only_invocation");
            g.At("turn 1");
            g.Put("Jean-Louis La Chaussette");
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(Urssaf);
            g.ToAttack();
            g.ExpectTargets(Urssaf, true);
            g.ExpectLife(1, 30f);
            g.Finish();
        }

        // ---- the order of the cards does not count ---------------------------------------------------------------

        [Test]
        public void combo_equipment_then_aura()
        {
            var g = Begin("combo_equipment_then_aura");
            g.At("turn 1");
            g.Put(Urssaf);
            g.Equip(Salami, 1, Urssaf);
            g.Put("Babs");
            AttackAtTheSecondTurn(g, Urssaf, 24.5f);
            g.Finish();
        }

        [Test]
        public void combo_field_then_invocation()
        {
            var g = Begin("combo_field_then_invocation");
            g.At("turn 1");
            g.Put(Japon);
            g.Put(Fantome);
            AttackAtTheSecondTurn(g, Fantome, 26f);
            g.Finish();
        }

        [Test]
        public void combo_multiplier_after_field()
        {
            var g = Begin("combo_multiplier_after_field");
            g.At("turn 1");
            g.Put(Fantome);
            g.Put(Japon);
            g.Equip(Drooogue, 1, Fantome);
            AttackAtTheSecondTurn(g, Fantome, 18f);
            g.Finish();
        }

        [Test]
        public void combo_other_multiplier_and_field()
        {
            EquipmentAndField("combo_other_multiplier_and_field", true, "Merde tournoyante en plastique bleu", 22f);
        }

        [Test]
        public void combo_other_multiplier_after_field()
        {
            EquipmentAndField("combo_other_multiplier_after_field", false, "Merde tournoyante en plastique bleu", 22f);
        }

        // ---- a field that is replaced, a field whose effect is cancelled, an equipment that leaves ------------------

        [Test]
        public void combo_field_replaced()
        {
            var g = Begin("combo_field_replaced");
            g.At("turn 1");
            g.Put(Fantome);
            g.Put(Japon);
            g.Choose("Zozan Kebab");
            g.Put("Faux raccord");
            g.ExpectIn("field card", 1, "Zozan Kebab");
            g.ExpectOut("invocations", 1, Fantome);
            g.Finish();
        }

        [Test]
        public void combo_multiplier_equipment_first_field_cancelled()
        {
            var g = Begin("combo_multiplier_equipment_first_field_cancelled");
            g.At("turn 1");
            g.Put(Fantome);
            g.Equip(Drooogue, 1, Fantome);
            g.Put(Japon);
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn");
            g.Put("Filtre dégueulasse FMV");
            g.ToAttack();
            g.Attack(Fantome, Player);
            g.ExpectLife(2, 21f);
            g.Finish();
        }

        [Test]
        public void combo_multiplier_equipment_first_equipment_leaves()
        {
            var g = Begin("combo_multiplier_equipment_first_equipment_leaves");
            g.At("turn 1");
            g.Put(Fantome);
            g.Equip(Drooogue, 1, Fantome);
            g.Put(Japon);
            g.Equip("Petite culotte", 1, Fantome);
            AttackAtTheSecondTurn(g, Fantome, 26f);
            g.Finish();
        }

        [Test]
        public void combo_multiplier_field_first_field_cancelled()
        {
            var g = Begin("combo_multiplier_field_first_field_cancelled");
            g.At("turn 1");
            g.Put(Fantome);
            g.Put(Japon);
            g.Equip(Drooogue, 1, Fantome);
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn");
            g.Put("Filtre dégueulasse FMV");
            g.ToAttack();
            g.Attack(Fantome, Player);
            g.ExpectLife(2, 21f);
            g.Finish();
        }

        [Test]
        public void combo_multiplier_field_first_equipment_leaves()
        {
            var g = Begin("combo_multiplier_field_first_equipment_leaves");
            g.At("turn 1");
            g.Put(Fantome);
            g.Put(Japon);
            g.Equip(Drooogue, 1, Fantome);
            g.Equip("Petite culotte", 1, Fantome);
            AttackAtTheSecondTurn(g, Fantome, 26f);
            g.Finish();
        }

        // ---- an invocation that comes under control, is attacked twice or leaves -------------------------------------

        [Test]
        public void combo_control_and_attack()
        {
            var g = Begin("combo_control_and_attack");
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(Urssaf);
            g.At("second turn of player 1");
            g.EndTurn();
            g.Put("Youtube Money");
            g.ExpectIn("invocations", 1, Urssaf);
            g.ToAttack();
            g.Attack(Urssaf, Player);
            g.ExpectLife(2, 27f);
            g.Finish();
        }

        [Test]
        public void combo_control_ends_with_the_turn()
        {
            var g = Begin("combo_control_ends_with_the_turn");
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(Urssaf);
            g.At("second turn of player 1");
            g.EndTurn();
            g.Put("Youtube Money");
            g.ExpectIn("invocations", 1, Urssaf);
            g.At("turn of player 2, again");
            g.EndTurn();
            g.ExpectIn("invocations", 2, Urssaf);
            g.ExpectOut("invocations", 1, Urssaf);
            g.Finish();
        }

        [Test]
        public void combo_controlled_card_counts()
        {
            var g = Begin("combo_controlled_card_counts");
            g.At("turn 1");
            g.Put(JeuPourri);
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(Urssaf);
            g.At("second turn of player 1");
            g.EndTurn();
            g.Put("Youtube Money");
            g.ExpectIn("invocations", 1, Urssaf);
            g.Put("Bolossage gratuit");
            g.ExpectLife(2, 25f);
            g.Finish();
        }

        [Test]
        public void combo_swap_ends_with_the_turn()
        {
            var g = Begin("combo_swap_ends_with_the_turn");
            g.At("turn 1");
            g.Put(JeuPourri);
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn, no attack");
            g.Put("Mauvais doublage");
            g.At("passing to the third turn");
            g.PassTurns(2);
            g.At("third turn, attack phase");
            g.ToAttack();
            g.Attack(JeuPourri, Player);
            g.ExpectLife(2, 28.5f);
            g.Finish();
        }

        [Test]
        public void combo_double_attack_ends_with_the_turn()
        {
            var g = Begin("combo_double_attack_ends_with_the_turn");
            g.At("turn 1");
            g.Put(Fantome);
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn, no attack");
            g.Put("Petite portion de « riz »");
            g.At("passing to the third turn");
            g.PassTurns(2);
            g.At("third turn, attack phase");
            g.ToAttack();
            g.Attack(Fantome, Player);
            g.ExpectLife(2, 27f);
            g.ExpectAttackOffered(Fantome, false);
            g.Finish();
        }

        // ---- what leaves with what -------------------------------------------------------------------------------------

        [Test]
        public void combo_destroyed_by_effect_comes_back()
        {
            var g = PlayerTwoPutsDownThenSqualala("combo_destroyed_by_effect_comes_back", "Jean-Marc Soul");
            g.ExpectOut("invocations", 2, "Jean-Marc Soul");
            g.At("next turn of player 2");
            g.EndTurn();
            g.ExpectIn("hand", 2, "Jean-Marc Soul");
            g.Finish();
        }

        [Test]
        public void combo_destroyed_by_effect_no_revenge()
        {
            var g = Begin("combo_destroyed_by_effect_no_revenge");
            g.At("turn 1");
            g.Put(Fantome);
            g.At("turn of player 2");
            g.EndTurn();
            g.Put("Sandrine le porte-manteau extraterrestre");
            g.At("second turn of player 1");
            g.EndTurn();
            g.Put("Squalala !");
            g.ExpectOut("invocations", 2, "Sandrine le porte-manteau extraterrestre");
            g.ExpectIn("invocations", 1, Fantome);
            g.Finish();
        }

        [Test]
        public void combo_support_stays_for_the_turn()
        {
            var g = AlphaManLosesItsSupport("combo_support_stays_for_the_turn");
            g.At("attack phase of player 2");
            g.ToAttack();
            g.ExpectIn("invocations", 1, "Alpha Man");
            g.Finish();
        }

        [Test]
        public void combo_support_destroyed()
        {
            var g = AlphaManLosesItsSupport("combo_support_destroyed");
            g.At("turn of player 1 starts");
            g.EndTurn();
            g.ExpectTurnOf(1);
            g.ExpectOut("invocations", 1, "Alpha Man");
            g.Finish();
        }

        [Test]
        public void combo_sent_back_with_equipment()
        {
            var g = Begin("combo_sent_back_with_equipment");
            g.At("turn 1");
            g.Put(Fantome);
            g.Equip(Salami, 1, Fantome);
            g.Put("Bébé Terreur-Nocturne");
            g.ExpectIn("hand", 1, Fantome);
            g.ExpectOut("invocations", 1, Fantome);
            NoEquipmentOnTheBoard(g, Salami);
            g.Finish();
        }

        [Test]
        public void combo_orphan_equipment_gives_nothing()
        {
            var g = Begin("combo_orphan_equipment_gives_nothing");
            g.At("turn 1");
            g.Put(Fantome);
            g.Equip(Salami, 1, Fantome);
            g.Put("Bébé Terreur-Nocturne");
            g.ExpectIn("hand", 1, Fantome);
            AttackAtTheSecondTurn(g, "Bébé Terreur-Nocturne", 29f);
            g.Finish();
        }

        [Test]
        public void combo_host_destroyed_with_equipment()
        {
            var g = Begin("combo_host_destroyed_with_equipment");
            g.At("turn 1");
            g.Put(Fantome);
            g.Equip(Salami, 1, Fantome);
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(Urssaf);
            g.ToAttack();
            g.Attack(Urssaf, Fantome);
            g.ExpectOut("invocations", 1, Fantome);
            g.ExpectIn("yellow bin", 1, Salami);
            g.Finish();
        }

        [Test]
        public void combo_aura_source_destroyed()
        {
            var g = Begin("combo_aura_source_destroyed");
            g.At("turn 1");
            g.Put(Urssaf);
            g.Put("Babs");
            g.At("turn of player 2");
            g.EndTurn();
            g.Choose("Babs");
            g.Put("Squalala !");
            g.ExpectOut("invocations", 1, "Babs");
            g.At("second turn of player 1");
            g.EndTurn();
            g.ToAttack();
            g.Attack(Urssaf, Player);
            g.ExpectLife(2, 27f);
            g.Finish();
        }

        [Test]
        public void combo_sacrifice_comes_back()
        {
            var g = Begin("combo_sacrifice_comes_back");
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(Urssaf);
            g.ToAttack();
            g.Attack(Urssaf, Player);
            g.ExpectLife(1, 27f);
            g.At("second turn of player 1");
            g.EndTurn();
            g.Put("Jean-Marc Soul");
            g.Put("Kebab magique");
            g.ExpectOut("invocations", 1, "Jean-Marc Soul");
            g.At("passing to the third turn");
            g.PassTurns(2);
            g.ExpectIn("hand", 1, "Jean-Marc Soul");
            g.Finish();
        }

        [Test]
        public void combo_mass_destruction_and_comes_back()
        {
            var g = Begin("combo_mass_destruction_and_comes_back");
            g.At("turn 1");
            g.Put("Jean-Marc Soul");
            g.Put("Le grenier");
            g.Put("Croisement des effluves");
            g.ExpectOut("invocations", 1, "Jean-Marc Soul");
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.ExpectIn("hand", 1, "Jean-Marc Soul");
            g.Finish();
        }

        // ---- shields, targets and counted hands ---------------------------------------------------------------------

        [Test]
        public void combo_shield_against_direct_equipment()
        {
            var g = Begin("combo_shield_against_direct_equipment");
            g.At("turn 1");
            g.Put(Fantome);
            g.Equip("Turbo Cradozaure", 1, Fantome);
            g.At("turn of player 2");
            g.EndTurn();
            g.Put("Sceaux magiques");
            g.Put(JeuPourri);
            g.At("second turn of player 1");
            g.EndTurn();
            g.ToAttack();
            g.Attack(Fantome, Player);
            g.ExpectLife(2, 30f);
            g.Finish();
        }

        [Test]
        public void combo_taunt_narrows_targets()
        {
            var g = TauntOnTheBoard("combo_taunt_narrows_targets");
            g.Put(Urssaf);
            g.ToAttack();
            g.ExpectTargets(Urssaf, true, "Tentacules");
            g.Finish();
        }

        [Test]
        public void combo_taunt_and_direct_equipment()
        {
            var g = TauntOnTheBoard("combo_taunt_and_direct_equipment");
            g.Put(JeuPourri);
            g.Equip("Turbo Cradozaure", 2, JeuPourri);
            g.ToAttack();
            g.ExpectTargets(JeuPourri, true, "Tentacules", Player);
            g.Finish();
        }

        [Test]
        public void combo_shield_counts_three()
        {
            var g = Begin("combo_shield_counts_three");
            var attackers = new[] { Urssaf, "Rémi", Fantome };
            g.At("turn 1");
            g.Put("Sceaux magiques");
            g.At("turn of player 2");
            g.EndTurn();
            foreach (var attacker in attackers) g.Put(attacker);
            g.ToAttack();
            foreach (var attacker in attackers) g.Attack(attacker, Player);
            g.ExpectLife(1, 30f);
            g.At("passing to the next turn of player 2");
            g.PassTurns(2);
            g.ToAttack();
            g.Attack(Urssaf, Player);
            g.ExpectLife(1, 27f);
            g.Finish();
        }

        [Test]
        public void combo_count_at_play_time()
        {
            var g = Begin("combo_count_at_play_time");
            g.At("turn of player 2");
            g.EndTurn();
            g.ExpectHandCount(2, 6);
            g.At("second turn of player 1");
            g.EndTurn();
            g.Put("Torture Ninja");
            g.ExpectLife(2, 24f);
            g.Finish();
        }

        [Test]
        public void combo_count_after_discard()
        {
            var g = Begin("combo_count_after_discard");
            g.At("turn 1");
            g.Put("Passage secret dans le mur du voisin");
            g.ExpectHandCount(2, 4);
            g.Put("Torture Ninja");
            g.ExpectLife(2, 26f);
            g.Finish();
        }

        [Test]
        public void combo_hand_bonus_follows_the_hand()
        {
            var g = Begin("combo_hand_bonus_follows_the_hand");
            g.At("turn 1");
            g.Put(Fantome);
            g.Equip("Cassette VHS", 1, Fantome);
            g.Put(JeuPourri);
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn, attack phase");
            g.ExpectHandCount(1, 4);
            g.ToAttack();
            g.Attack(Fantome, Player);
            g.ExpectLife(2, 26f);
            g.Finish();
        }

        [Test]
        public void combo_hand_bonus_and_extra_draw()
        {
            var g = Begin("combo_hand_bonus_and_extra_draw");
            g.At("turn 1");
            g.Put(Fantome);
            g.Equip("Cassette VHS", 1, Fantome);
            g.Put("Le grenier");
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn, attack phase");
            g.ExpectHandCount(1, 5);
            g.ToAttack();
            g.Attack(Fantome, Player);
            g.ExpectLife(2, 25.75f);
            g.Finish();
        }

        [Test]
        public void combo_gift_and_equipment()
        {
            var g = Begin("combo_gift_and_equipment");
            g.At("turn 1");
            g.Put("Fisti");
            g.Put("Sangoku");
            g.UseAction("Sangoku");
            g.Equip(Salami, 1, "Fisti");
            AttackAtTheSecondTurn(g, "Fisti", 23.5f);
            g.Finish();
        }

        [Test]
        public void combo_life_stays_at_thirty()
        {
            var g = Begin("combo_life_stays_at_thirty");
            g.At("turn 1");
            g.Put("Prof de SVT");
            g.Put("Lycée magique Georges Pompidou");
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn");
            g.ExpectLife(1, 30f);
            g.Finish();
        }

        // ---- Convocation au lycée and Patate (answers of the game's Discord, 2026-12-21) -----------------------------

        [Test]
        public void combo_convocation_adds_a_family()
        {
            var g = Begin("combo_convocation_adds_a_family");
            g.At("turn 1");
            g.Put("Cliché Raciste");
            g.Put("Canardcity");
            g.Put("Convocation au lycée");
            g.ExpectFamilies(1, "Cliché Raciste", "Japan", "Comics");
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn");
            g.ExpectIn("invocations", 1, "Tentacules");
            g.ToAttack();
            g.Attack("Cliché Raciste", Player);
            g.ExpectLife(2, 27f);
            g.Finish();
        }

        [Test]
        public void combo_patate_player_picks_protector()
        {
            var g = Begin("combo_patate_player_picks_protector");
            g.At("turn 1");
            g.Put("Patate");
            g.Put(JeuPourri);
            g.Put("Bon flic");
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(Urssaf);
            g.ToAttack();
            g.Attack(Urssaf, "Patate");
            g.ExpectWindow("Patate", JeuPourri, "Bon flic");
            g.Finish();
        }

        private static void NoEquipmentOnTheBoard(CardRuleDriver g, string equipment)
        {
            foreach (var player in new[] { 1, 2 })
            {
                foreach (var invocation in g.Zone("invocations", player))
                {
                    if (CardRuleDriver.SameTitle(g.EquipmentOf(player, invocation), equipment)) g.Add($"{equipment}: still in the equipment of player {player}");
                }
            }
        }
    }
}
