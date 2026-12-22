using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace JDG.Acceptance.EditMode
{
    /// <summary>
    /// F69.1 and F69.2: the fixture JDG.CardRules.CardRuleGame plays a case from its description in EditMode, through the
    /// services of the game, with no scene, and each of the 141 cases of the group "cards" of card-rule-cases.json (copied
    /// beside this file with jdg-vendor) has a test named after its id that plays what the case states and checks the result
    /// it states. The fixture is reached by type name (see CardRuleDriver), so this file compiles before the fixture exists;
    /// every test then fails with "CardRuleGame: type not found". Each case reports all its faults in one assertion.
    /// </summary>
    [TestFixture]
    public class CardRuleCasesAcceptanceTests
    {
        private const string Fantome = "Fantôme De Japonaise";
        private const string Urssaf = "Captain URSSAF";
        private const string JeuPourri = "Jeu pourri";
        private const string Salami = "Le salami";
        private const string Japon = "Le Japon";
        private const string Player = "Player";
        private const int CardCases = 141;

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

        // ---- F69.1: the fixture ---------------------------------------------------------------------------------

        [Test]
        public void test_f69_1_a_game_starts_from_two_lists_of_card_titles()
        {
            _game.Require();
            _game.BeginGame(
                new[] { JeuPourri, "Bon flic", "Gilles Valentin", "Inspecteur Magret", "Karim", "Max", "Kechua" },
                new string[0]);
            _game.At("start");

            _game.ExpectHandIs(1, JeuPourri, "Bon flic", "Gilles Valentin", "Inspecteur Magret", "Karim", "Max");
            _game.ExpectPileCount(1, 24);
            if (_game.Zone("pile", 1).LastOrDefault() != "Kechua") _game.Add($"top of the pile of player 1 {_game.Zone("pile", 1).LastOrDefault() ?? "none"}, expected Kechua");
            _game.ExpectHandCount(2, 5);
            _game.ExpectPileCount(2, 25);
            _game.ExpectLife(1, 30f);
            _game.ExpectLife(2, 30f);
            _game.ExpectTurnOf(1);
            _game.ExpectLabel("Joueur 1");
            foreach (var player in new[] { 1, 2 })
            {
                foreach (var zone in new[] { "invocations", "yellow bin", "effect cards", "field card" })
                {
                    if (_game.Zone(zone, player).Length != 0) _game.Add($"the {zone} of player {player} is not empty at the start");
                }
            }

            _game.Finish();
        }

        [Test]
        public void test_f69_1_the_fixture_plays_cards_through_the_game_services()
        {
            _game.Require();
            _game.BeginGame(new[] { Fantome, Salami, Japon }, new string[0]);

            _game.At("turn 1");
            _game.ExpectOffered(Fantome, true);
            _game.Put(Fantome);
            _game.ExpectIn("invocations", 1, Fantome);
            _game.ExpectOffered(Salami, true);
            _game.Equip(Salami, 1, Fantome);
            _game.ExpectEquipment(1, Fantome, Salami);
            _game.ExpectStars(1, Fantome, 5f, 2f);
            _game.Put(Japon);
            _game.ExpectIn("field card", 1, Japon);
            _game.ExpectStars(1, Fantome, 6f, 2f);
            _game.ExpectAttackOffered(Fantome, false);

            _game.At("end of turn 1");
            _game.EndTurn();
            _game.ExpectTurnOf(2);
            _game.ExpectLabel("Joueur 2");
            _game.EndTurn();
            _game.ExpectTurnOf(1);

            _game.At("second turn of player 1");
            _game.ToAttack();
            _game.ExpectAttackOffered(Fantome, true);
            _game.ExpectTargets(Fantome, true, Player);
            _game.Attack(Fantome, Player);
            _game.ExpectLife(2, 24f);
            _game.ExpectLife(1, 30f);
            _game.Finish();
        }

        [Test]
        public void test_f69_1_the_fixture_needs_no_scene_and_its_dialogs_answer_at_once()
        {
            _game.Require();
            var scene = SceneManager.GetActiveScene().path;
            var sceneCount = SceneManager.sceneCount;
            _game.BeginGame(
                new[] { "Faux raccord", JeuPourri, "Bon flic", "Gilles Valentin", "Inspecteur Magret", "Karim", Japon, "Zozan Kebab" },
                new string[0]);

            _game.At("turn 1");
            _game.Choose("Zozan Kebab");
            _game.Put("Faux raccord");
            _game.ExpectIn("field card", 1, "Zozan Kebab");
            if (!_game.Shown.Any(line => line.StartsWith("window \"", StringComparison.Ordinal))) _game.Add("no card window recorded in Shown");

            _game.At("after the game");
            if (SceneManager.GetActiveScene().path != scene || SceneManager.sceneCount != sceneCount) _game.Add("the fixture loaded or opened a scene");

            try
            {
                _game.Call("Start", new[] { "No such card of the game" }, new string[0]);
                _game.Add("Start: no ArgumentException for an unknown title");
            }
            catch (ArgumentException error)
            {
                if (!error.Message.Contains("no card of that title")) _game.Add($"Start: ArgumentException \"{error.Message}\", expected \"<title>: no card of that title\"");
            }
            catch (Exception error)
            {
                _game.Add($"Start: {error.GetType().Name}, expected ArgumentException");
            }

            try
            {
                _game.Call("StartCase", CardRuleDriver.CasesPath, "no_such_case");
                _game.Add("StartCase: no ArgumentException for an unknown case");
            }
            catch (ArgumentException error)
            {
                if (error.Message != "no_such_case: no case in card-rule-cases.json") _game.Add($"StartCase: ArgumentException \"{error.Message}\", expected \"no_such_case: no case in card-rule-cases.json\"");
            }
            catch (Exception error)
            {
                _game.Add($"StartCase: {error.GetType().Name}, expected ArgumentException");
            }

            _game.Finish();
        }

        // ---- F69.2: each case of the group "cards" has its test ---------------------------------------------------

        [Test]
        public void EveryCaseOfTheGroupCards_HasItsTest()
        {
            var failures = new List<string>();
            _game.Require();
            var ids = _game.CaseIds("cards", failures);
            if (ids != null) CheckTests(ids, failures);
            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        [Test]
        public void test_f69_2_the_group_cards_has_141_cases_and_a_test_named_after_each()
        {
            var failures = new List<string>();
            _game.Require();
            var ids = _game.CaseIds("cards", failures);
            if (ids != null)
            {
                if (ids.Length != CardCases) failures.Add($"{CardRuleDriver.CasesFile}: cards: {ids.Length} cases, expected {CardCases}");
                CheckTests(ids, failures);
            }

            if (failures.Count > 0) Assert.Fail(string.Join("\n", failures));
        }

        private static void CheckTests(string[] ids, List<string> failures)
        {
            foreach (var id in ids)
            {
                var method = typeof(CardRuleCasesAcceptanceTests).GetMethod(id, BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
                if (method == null || method.GetCustomAttributes(typeof(TestAttribute), false).Length == 0)
                {
                    failures.Add($"{CardRuleDriver.CasesFile}: cards: {id} has no test");
                }
            }
        }

        // ---- shapes of case ----------------------------------------------------------------------------------------

        private CardRuleDriver Begin(string id)
        {
            _game.BeginCase(id);
            return _game;
        }

        /// <summary>Alone in a game that starts, the card is in the hand and "Poser la carte" is greyed.</summary>
        private void Condition(string id, string card)
        {
            var g = Begin(id);
            g.At("turn 1");
            g.ExpectIn("hand", 1, card);
            g.ExpectOffered(card, false);
            g.Finish();
        }

        /// <summary>Put down at the first turn, the card attacks player two directly at the second turn.</summary>
        private void DirectAttack(string id, string card, float life)
        {
            var g = Begin(id);
            g.At("turn 1");
            g.Put(card);
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn, attack phase");
            g.ToAttack();
            g.Attack(card, Player);
            g.ExpectLife(2, life);
            g.Finish();
        }

        /// <summary>An equipment on Fantôme De Japonaise, then the direct attack of the second turn.</summary>
        private void EquippedAttack(string id, string equipment, float life)
        {
            var g = Begin(id);
            g.At("turn 1");
            g.Put(Fantome);
            g.Equip(equipment, 1, Fantome);
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn, attack phase");
            g.ToAttack();
            g.Attack(Fantome, Player);
            g.ExpectLife(2, life);
            g.Finish();
        }

        /// <summary>An invocation and a field card, then the direct attack of the second turn.</summary>
        private void FieldAttack(string id, string invocation, string field, float life)
        {
            var g = Begin(id);
            g.At("turn 1");
            g.Put(invocation);
            g.Put(field);
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn, attack phase");
            g.ToAttack();
            g.Attack(invocation, Player);
            g.ExpectLife(2, life);
            g.Finish();
        }

        /// <summary>Two invocations put down; the first one attacks directly at the second turn.</summary>
        private void BonusAttack(string id, string attacker, string other, float life)
        {
            var g = Begin(id);
            g.At("turn 1");
            g.Put(attacker);
            g.Put(other);
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn, attack phase");
            g.ToAttack();
            g.Attack(attacker, Player);
            g.ExpectLife(2, life);
            g.Finish();
        }

        /// <summary>The card put down brings another card from the pile to the hand.</summary>
        private void Fetch(string id, string card, string fetched)
        {
            var g = Begin(id);
            g.At("turn 1");
            g.ExpectIn("pile", 1, fetched);
            g.Put(card);
            g.ExpectIn("hand", 1, fetched);
            g.ExpectOut("pile", 1, fetched);
            g.Finish();
        }

        /// <summary>The card put down also puts another card on the board, from the pile.</summary>
        private void Invoked(string id, string card, string invoked)
        {
            var g = Begin(id);
            g.At("turn 1");
            g.ExpectIn("pile", 1, invoked);
            g.Put(card);
            g.ExpectIn("invocations", 1, invoked);
            g.ExpectOut("pile", 1, invoked);
            g.Finish();
        }

        /// <summary>Player two puts Captain URSSAF down and attacks the target of player one; both turns are played.</summary>
        private CardRuleDriver UrssafAttacks(string id, Action playerOne, string target)
        {
            var g = Begin(id);
            g.At("turn 1");
            playerOne();
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(Urssaf);
            g.ToAttack();
            g.Attack(Urssaf, target);
            return g;
        }

        // ---- conditions of invocation (23) ------------------------------------------------------------------------

        [Test] public void card_alpha_man_condition() { Condition("card_alpha_man_condition", "Alpha Man"); }
        [Test] public void card_alpha_v_de_gelganech_condition() { Condition("card_alpha_v_de_gelganech_condition", "Alpha V De Gelganech"); }
        [Test] public void card_benzaie_condition() { Condition("card_benzaie_condition", "Benzaie"); }
        [Test] public void card_canardman_condition() { Condition("card_canardman_condition", "Canardman"); }
        [Test] public void card_dictateur_sympa_condition() { Condition("card_dictateur_sympa_condition", "Dictateur Sympa"); }
        [Test] public void card_enfant_de_juron_condition() { Condition("card_enfant_de_juron_condition", "Enfant De Juron"); }
        [Test] public void card_georges_tuseki_condition() { Condition("card_georges_tuseki_condition", "Georges Tuséki"); }
        [Test] public void card_henry_potdebeurre_condition() { Condition("card_henry_potdebeurre_condition", "Henry Potdebeurre"); }
        [Test] public void card_jean_claude_condition() { Condition("card_jean_claude_condition", "Jean-Claude"); }
        [Test] public void card_jean_guy_condition() { Condition("card_jean_guy_condition", "Jean-Guy"); }
        [Test] public void card_koaloutre_ornithambas_lapinzord_nain_de_californie_condition() { Condition("card_koaloutre_ornithambas_lapinzord_nain_de_californie_condition", "Koaloutre-Ornithambas Lapinzord nain de Californie"); }
        [Test] public void card_l_homme_banane_condition() { Condition("card_l_homme_banane_condition", "L'homme-banane"); }
        [Test] public void card_la_mort_condition() { Condition("card_la_mort_condition", "La Mort"); }
        [Test] public void card_la_petite_fille_condition() { Condition("card_la_petite_fille_condition", "La Petite Fille"); }
        [Test] public void card_lolhitler_condition() { Condition("card_lolhitler_condition", "Lolhitler"); }
        [Test] public void card_mecha_granolax_condition() { Condition("card_mecha_granolax_condition", "Mecha-Granolax"); }
        [Test] public void card_moise_le_plus_grand_de_tous_les_hebreux_condition() { Condition("card_moise_le_plus_grand_de_tous_les_hebreux_condition", "Moïse, le plus grand de tous les hébreux"); }
        [Test] public void card_patron_d_infogrames_condition() { Condition("card_patron_d_infogrames_condition", "Patron D'Infogrames"); }
        [Test] public void card_professeur_humblebundledore_condition() { Condition("card_professeur_humblebundledore_condition", "Professeur Humblebundledore"); }
        [Test] public void card_sailor_justice_condition() { Condition("card_sailor_justice_condition", "Sailor Justice"); }
        [Test] public void card_starlight_unicorn_condition() { Condition("card_starlight_unicorn_condition", "Starlight Unicorn"); }
        [Test] public void card_tentacules_condition() { Condition("card_tentacules_condition", "Tentacules"); }
        [Test] public void card_vieux_sage_condition() { Condition("card_vieux_sage_condition", "Vieux Sage"); }

        // ---- invocations without effect, attacking directly at the second turn (33) -------------------------------

        [Test] public void card_amiral_omega_3_attack() { DirectAttack("card_amiral_omega_3_attack", "Amiral Oméga 3", 27f); }
        [Test] public void card_archibald_von_grenier_attack() { DirectAttack("card_archibald_von_grenier_attack", "Archibald Von Grenier", 28f); }
        [Test] public void card_barry_redfield_attack() { DirectAttack("card_barry_redfield_attack", "Barry Redfield", 27.5f); }
        [Test] public void card_bon_flic_attack() { DirectAttack("card_bon_flic_attack", "Bon flic", 28f); }
        [Test] public void card_cap_tain_iglou_attack() { DirectAttack("card_cap_tain_iglou_attack", "Cap'tain Iglou", 27f); }
        [Test] public void card_captain_urssaf_attack() { DirectAttack("card_captain_urssaf_attack", Urssaf, 27f); }
        [Test] public void card_david_goodenough_attack() { DirectAttack("card_david_goodenough_attack", "David Goodenough", 27.5f); }
        [Test] public void card_fantome_de_japonaise_attack() { DirectAttack("card_fantome_de_japonaise_attack", Fantome, 27f); }
        [Test] public void card_fisti_attack() { DirectAttack("card_fisti_attack", "Fisti", 27.5f); }
        [Test] public void card_gilles_valentin_attack() { DirectAttack("card_gilles_valentin_attack", "Gilles Valentin", 28f); }
        [Test] public void card_inspecteur_magret_attack() { DirectAttack("card_inspecteur_magret_attack", "Inspecteur Magret", 28f); }
        [Test] public void card_jacques_chirac_en_3d_attack() { DirectAttack("card_jacques_chirac_en_3d_attack", "Jacques Chirac en 3D", 27f); }
        [Test] public void card_jean_cule_attack() { DirectAttack("card_jean_cule_attack", "Jean-Cule", 28f); }
        [Test] public void card_jean_michel_bruitages_attack() { DirectAttack("card_jean_michel_bruitages_attack", "Jean-Michel Bruitages", 27f); }
        [Test] public void card_jean_philippe_hardfist_attack() { DirectAttack("card_jean_philippe_hardfist_attack", "Jean-Philippe Hardfist", 27f); }
        [Test] public void card_jeu_pourri_attack() { DirectAttack("card_jeu_pourri_attack", JeuPourri, 28.5f); }
        [Test] public void card_joueur_du_grenier_attack() { DirectAttack("card_joueur_du_grenier_attack", "Joueur Du Grenier", 27f); }
        [Test] public void card_jerome_attack() { DirectAttack("card_jerome_attack", "Jérôme", 28f); }
        [Test] public void card_karim_attack() { DirectAttack("card_karim_attack", "Karim", 27.5f); }
        [Test] public void card_kechua_attack() { DirectAttack("card_kechua_attack", "Kechua", 28f); }
        [Test] public void card_l_aigle_de_la_nuit_attack() { DirectAttack("card_l_aigle_de_la_nuit_attack", "L'Aigle De La Nuit", 27f); }
        [Test] public void card_le_pygargue_attack() { DirectAttack("card_le_pygargue_attack", "Le Pygargue", 28f); }
        [Test] public void card_le_pyro_barbare_attack() { DirectAttack("card_le_pyro_barbare_attack", "Le Pyro-Barbare", 27f); }
        [Test] public void card_le_chevalier_noir_attack() { DirectAttack("card_le_chevalier_noir_attack", "Le chevalier noir", 28f); }
        [Test] public void card_mauvais_flic_attack() { DirectAttack("card_mauvais_flic_attack", "Mauvais flic", 27f); }
        [Test] public void card_max_attack() { DirectAttack("card_max_attack", "Max", 27.5f); }
        [Test] public void card_petite_caille_attack() { DirectAttack("card_petite_caille_attack", "Petite caille", 27f); }
        [Test] public void card_prof_de_svt_attack() { DirectAttack("card_prof_de_svt_attack", "Prof de SVT", 28f); }
        [Test] public void card_professeur_rogue_like_attack() { DirectAttack("card_professeur_rogue_like_attack", "Professeur Rogue-Like", 27f); }
        [Test] public void card_remi_attack() { DirectAttack("card_remi_attack", "Rémi", 27f); }
        [Test] public void card_seb_du_grenier_attack() { DirectAttack("card_seb_du_grenier_attack", "Seb Du Grenier", 27f); }
        [Test] public void card_sylvain_fils_de_sylvain_roi_des_elfes_attack() { DirectAttack("card_sylvain_fils_de_sylvain_roi_des_elfes_attack", "Sylvain, Fils de Sylvain, Roi des Elfes", 28f); }
        [Test] public void card_texas_granger_attack() { DirectAttack("card_texas_granger_attack", "Texas Granger", 27.5f); }

        // ---- equipment on Fantôme De Japonaise (11) ---------------------------------------------------------------

        [Test]
        public void card_armure_trop_lourde_equipment()
        {
            var g = Begin("card_armure_trop_lourde_equipment");
            g.At("turn 1");
            g.Put(Fantome);
            g.Equip("Armure trop lourde", 1, Fantome);
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn, attack phase");
            g.ToAttack();
            g.ExpectAttackOffered(Fantome, false);
            g.Finish();
        }

        [Test] public void card_canarang_equipment() { EquippedAttack("card_canarang_equipment", "Canarang", 26f); }
        [Test] public void card_cassette_vhs_equipment() { EquippedAttack("card_cassette_vhs_equipment", "Cassette VHS", 25.75f); }
        [Test] public void card_cosplay_pourri_equipment() { EquippedAttack("card_cosplay_pourri_equipment", "Cosplay pourri", 28f); }
        [Test] public void card_deltaplane_equipment() { EquippedAttack("card_deltaplane_equipment", "Deltaplane", 29f); }
        [Test] public void card_la_drooogue_equipment() { EquippedAttack("card_la_drooogue_equipment", "La drooogue !", 21f); }
        [Test] public void card_le_salami_equipment() { EquippedAttack("card_le_salami_equipment", Salami, 25f); }
        [Test] public void card_main_bionique_equipment() { EquippedAttack("card_main_bionique_equipment", "Main bionique", 24f); }
        [Test] public void card_merde_magique_en_plastique_rose_equipment() { EquippedAttack("card_merde_magique_en_plastique_rose_equipment", "Merde magique en plastique rose", 26f); }
        [Test] public void card_merde_tournoyante_en_plastique_bleu_equipment() { EquippedAttack("card_merde_tournoyante_en_plastique_bleu_equipment", "Merde tournoyante en plastique bleu", 24f); }
        [Test] public void card_tatouage_golde_equipment() { EquippedAttack("card_tatouage_golde_equipment", "Tatouage goldé", 29f); }

        // ---- field cards (6) --------------------------------------------------------------------------------------

        [Test] public void card_canardcity_field() { FieldAttack("card_canardcity_field", Urssaf, "Canardcity", 25f); }
        [Test] public void card_foret_des_elfes_sylvains_field() { FieldAttack("card_foret_des_elfes_sylvains_field", "Le Pyro-Barbare", "Forêt des elfes sylvains", 26.5f); }
        [Test] public void card_le_hard_corner_field() { FieldAttack("card_le_hard_corner_field", "Petite caille", "Le Hard Corner", 25.5f); }
        [Test] public void card_le_japon_field() { FieldAttack("card_le_japon_field", Fantome, Japon, 26f); }
        [Test] public void card_magasin_de_jeux_video_du_coin_field() { FieldAttack("card_magasin_de_jeux_video_du_coin_field", "Jacques Chirac en 3D", "Magasin de jeux vidéo du coin", 28f); }
        [Test] public void card_studio_de_developpement_field() { FieldAttack("card_studio_de_developpement_field", "Rémi", "Studio de développement", 27.5f); }

        // ---- cards that bring another card ------------------------------------------------------------------------

        [Test] public void card_benzaie_jeune_fetch() { Fetch("card_benzaie_jeune_fetch", "Benzaie jeune", "Nounours"); }
        [Test] public void card_carole_du_service_marketing_fetch() { Fetch("card_carole_du_service_marketing_fetch", "Carole du service marketing", "Petite portions de « riz »"); }
        [Test] public void card_clodo_du_coin_fetch() { Fetch("card_clodo_du_coin_fetch", "Clodo du coin", "Lycée magique Georges Pompidou"); }
        [Test] public void card_frangipanus_fetch() { Fetch("card_frangipanus_fetch", "Frangipanus", "Zozan Kebab"); }
        [Test] public void card_gerard_choixpeau_fetch() { Fetch("card_gerard_choixpeau_fetch", "Gérard Choixpeau", "Convocation au lycée"); }
        [Test] public void card_le_hobbit_fetch() { Fetch("card_le_hobbit_fetch", "Le Hobbit", "Forêt des elfes sylvains"); }
        [Test] public void card_maman_fetch() { Fetch("card_maman_fetch", "Maman", "Benzaie jeune"); }
        [Test] public void card_spaghetti_fetch() { Fetch("card_spaghetti_fetch", "Spaghetti", "Patron D'Infogrames"); }
        [Test] public void card_cliche_raciste_invoke() { Invoked("card_cliche_raciste_invoke", "Cliché Raciste", "Tentacules"); }
        [Test] public void card_fourchette_invoke() { Invoked("card_fourchette_invoke", "Fourchette", "Dresseur de Bidulmon"); }
        [Test] public void card_poignee_de_porte_invoke() { Invoked("card_poignee_de_porte_invoke", "Poignée de porte", "Dresseur de Bidulmon"); }

        [Test]
        public void card_theodule_draw()
        {
            var g = Begin("card_theodule_draw");
            g.At("turn 1, before");
            g.ExpectHandCount(1, 6);
            g.At("turn 1, Théodule put down");
            g.Put("Théodule");
            g.ExpectHandCount(1, 7);
            g.Finish();
        }

        [Test]
        public void card_papy_grenier_one_turn()
        {
            var g = Begin("card_papy_grenier_one_turn");
            g.At("turn 1");
            g.Put("Papy Grenier");
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn");
            g.ExpectOut("invocations", 1, "Papy Grenier");
            g.ExpectIn("hand", 1, "La Mort");
            g.Finish();
        }

        [Test]
        public void card_bebe_terreur_nocturne_return()
        {
            var g = Begin("card_bebe_terreur_nocturne_return");
            g.At("turn 1");
            g.Put(JeuPourri);
            g.ExpectIn("invocations", 1, JeuPourri);
            g.Put("Bébé Terreur-Nocturne");
            g.ExpectOut("invocations", 1, JeuPourri);
            g.ExpectIn("hand", 1, JeuPourri);
            g.Finish();
        }

        // ---- bonuses counted on the board -------------------------------------------------------------------------

        [Test] public void card_david_gnouf_bonus() { BonusAttack("card_david_gnouf_bonus", "David Gnouf", "Rémi", 27f); }
        [Test] public void card_dresseur_de_bidulmon_bonus() { BonusAttack("card_dresseur_de_bidulmon_bonus", "Dresseur de Bidulmon", "Patate", 27f); }
        [Test] public void card_proprietaire_de_fistiland_bonus() { BonusAttack("card_proprietaire_de_fistiland_bonus", "Propriétaire De Fistiland", "Fisti", 27f); }
        [Test] public void card_nounours_bonus() { BonusAttack("card_nounours_bonus", "Nounours", "Benzaie jeune", 27.5f); }
        [Test] public void card_babs_bonus() { BonusAttack("card_babs_bonus", Urssaf, "Babs", 26.5f); }

        // ---- effect cards -----------------------------------------------------------------------------------------

        [Test]
        public void card_bolossage_gratuit_effect()
        {
            var g = Begin("card_bolossage_gratuit_effect");
            g.At("turn 1");
            g.Put(JeuPourri);
            g.Put("Bon flic");
            g.Put("Bolossage gratuit");
            g.ExpectLife(2, 25f);
            g.Finish();
        }

        [Test]
        public void card_bloue_touche_effect()
        {
            var g = Begin("card_bloue_touche_effect");
            g.At("turn 1");
            g.Put(JeuPourri);
            g.Put("Bon flic");
            g.ExpectHandCount(1, 4);
            g.Put("Bloue touche");
            g.ExpectHandCount(1, 5);
            g.Finish();
        }

        [Test]
        public void card_incendie_effect()
        {
            var g = Begin("card_incendie_effect");
            g.At("turn 1");
            g.Put("Le grenier");
            g.ExpectIn("field card", 1, "Le grenier");
            g.Put("Incendie");
            g.ExpectOut("field card", 1, "Le grenier");
            g.ExpectLife(1, 22.5f);
            g.Finish();
        }

        [Test]
        public void card_mauvais_doublage_effect()
        {
            var g = Begin("card_mauvais_doublage_effect");
            g.At("turn 1");
            g.Put(JeuPourri);
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn");
            g.Put("Mauvais doublage");
            g.ToAttack();
            g.Attack(JeuPourri, Player);
            g.ExpectLife(2, 26.5f);
            g.Finish();
        }

        [Test]
        public void card_petite_portions_de_riz_effect()
        {
            var g = Begin("card_petite_portions_de_riz_effect");
            g.At("turn 1");
            g.Put(Fantome);
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn");
            g.Put("Petite portions de « riz »");
            g.ToAttack();
            g.At("first attack");
            g.Attack(Fantome, Player);
            g.At("second attack");
            g.Attack(Fantome, Player);
            g.ExpectLife(2, 24f);
            g.Finish();
        }

        [Test]
        public void card_pains_aux_raisins_a_la_place_des_mains_effect()
        {
            var g = Begin("card_pains_aux_raisins_a_la_place_des_mains_effect");
            g.At("turn 1");
            g.Put(JeuPourri);
            g.Equip(Salami, 1, JeuPourri);
            g.ExpectEquipment(1, JeuPourri, Salami);
            g.Put("Pains aux raisins à la place des mains");
            g.ExpectEquipment(1, JeuPourri, null);
            g.Finish();
        }

        // ---- invocations attacked ---------------------------------------------------------------------------------

        [Test]
        public void card_jean_louis_la_chaussette_attacked()
        {
            var g = Begin("card_jean_louis_la_chaussette_attacked");
            g.At("turn 1");
            g.Put("Jean-Louis La Chaussette");
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(Urssaf);
            g.ToAttack();
            g.AttackIfOffered(Urssaf, "Jean-Louis La Chaussette");
            g.ExpectIn("invocations", 1, "Jean-Louis La Chaussette");
            g.Finish();
        }

        [Test]
        public void card_patate_attacked()
        {
            var g = UrssafAttacks("card_patate_attacked", () =>
            {
                _game.Put("Patate");
                _game.Put(JeuPourri);
            }, "Patate");
            g.ExpectIn("invocations", 1, "Patate");
            g.Finish();
        }

        [Test]
        public void card_sandrine_le_porte_manteau_extraterrestre_attacked()
        {
            var g = UrssafAttacks("card_sandrine_le_porte_manteau_extraterrestre_attacked", () => _game.Put("Sandrine le porte-manteau extraterrestre"), "Sandrine le porte-manteau extraterrestre");
            g.ExpectOut("invocations", 2, Urssaf);
            g.Finish();
        }

        [Test]
        public void card_jean_marc_soul_attacked()
        {
            var g = UrssafAttacks("card_jean_marc_soul_attacked", () => _game.Put("Jean-Marc Soul"), "Jean-Marc Soul");
            g.ExpectOut("invocations", 1, "Jean-Marc Soul");
            g.At("next turn of player 1");
            g.EndTurn();
            g.ExpectIn("hand", 1, "Jean-Marc Soul");
            g.Finish();
        }

        [Test]
        public void card_studio_de_scenaristes_canadien_attacked()
        {
            var g = UrssafAttacks("card_studio_de_scenaristes_canadien_attacked", () => _game.Put("Studio de scénaristes Canadien"), "Studio de scénaristes Canadien");
            g.At("next turn of player 1");
            g.EndTurn();
            g.ExpectIn("hand", 1, "Studio de scénaristes Canadien");
            g.Finish();
        }

        // ---- equipment that changes who can attack whom -----------------------------------------------------------

        [Test]
        public void card_hypno_boobs_equipment()
        {
            var g = Begin("card_hypno_boobs_equipment");
            g.At("turn 1");
            g.Put(Fantome);
            g.Equip("Hypno-boobs", 1, Fantome);
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(Urssaf);
            g.ToAttack();
            g.AttackIfOffered(Urssaf, Fantome);
            g.ExpectIn("invocations", 1, Fantome);
            g.Finish();
        }

        [Test]
        public void card_parachute_dore_equipment()
        {
            var g = Begin("card_parachute_dore_equipment");
            g.At("turn 1");
            g.Put(Fantome);
            g.Equip("Parachute doré", 1, Fantome);
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(Urssaf);
            g.ToAttack();
            g.ExpectDefence(1, Fantome, 3f);
            g.Attack(Urssaf, Fantome);
            g.ExpectOut("invocations", 1, Fantome);
            g.ExpectOut("invocations", 2, Urssaf);
            g.ExpectLife(1, 30f);
            g.Finish();
        }

        [Test]
        public void card_cicatrice_maudite_equipment()
        {
            var g = Begin("card_cicatrice_maudite_equipment");
            g.At("turn 1");
            g.Put(Fantome);
            g.Equip("Cicatrice maudite", 1, Fantome);
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(Urssaf);
            g.ToAttack();
            g.ExpectAttackOffered(Urssaf, false);
            g.Finish();
        }

        [Test]
        public void card_petite_culotte_equipment()
        {
            var g = Begin("card_petite_culotte_equipment");
            g.At("turn 1");
            g.Put(JeuPourri);
            g.Equip(Salami, 1, JeuPourri);
            g.Equip("Petite culotte", 1, JeuPourri);
            g.ExpectEquipment(1, JeuPourri, "Petite culotte");
            g.ExpectIn("yellow bin", 1, Salami);
            g.Finish();
        }

        [Test]
        public void card_turbo_cradozaure_equipment()
        {
            var g = Begin("card_turbo_cradozaure_equipment");
            g.At("turn 1");
            g.Put(Fantome);
            g.Equip("Turbo Cradozaure", 1, Fantome);
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(JeuPourri);
            g.At("second turn of player 1");
            g.EndTurn();
            g.ToAttack();
            g.ExpectTargets(Fantome, false, Player);
            g.Finish();
        }

        // ---- cards that bring another card, and the other effects -------------------------------------------------

        [Test]
        public void card_le_voisin_invoke()
        {
            var g = Begin("card_le_voisin_invoke");
            g.At("turn 1");
            g.ExpectIn("pile", 1, "Joueur Du Grenier");
            g.Put("Le voisin");
            if (!CardRuleDriver.Has(g.Zone("invocations", 1), "Joueur Du Grenier") && !CardRuleDriver.Has(g.Zone("invocations", 1), "Seb Du Grenier"))
            {
                g.Add("Joueur Du Grenier: not in the invocations of player 1");
            }

            g.Finish();
        }

        [Test]
        public void card_manuel_ferrara_fetch()
        {
            var g = Begin("card_manuel_ferrara_fetch");
            g.At("turn 1");
            g.ExpectIn("pile", 1, Salami);
            g.Choose(Salami);
            g.Put("Manuel Ferrara");
            g.ExpectIn("hand", 1, Salami);
            g.ExpectOut("pile", 1, Salami);
            g.Finish();
        }

        [Test]
        public void card_musique_de_mega_drive_effect()
        {
            var g = Begin("card_musique_de_mega_drive_effect");
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(JeuPourri);
            g.Put("Bon flic");
            g.At("second turn of player 1");
            g.EndTurn();
            g.Put("Musique de Mega Drive");
            g.ExpectLife(2, 25f);
            g.Finish();
        }

        [Test]
        public void card_squalala_effect()
        {
            var g = Begin("card_squalala_effect");
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(JeuPourri);
            g.At("second turn of player 1");
            g.EndTurn();
            g.Put("Squalala !");
            g.ExpectOut("invocations", 2, JeuPourri);
            g.Finish();
        }

        [Test]
        public void card_sceaux_magiques_effect()
        {
            var g = Begin("card_sceaux_magiques_effect");
            g.At("turn 1");
            g.Put("Sceaux magiques");
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(Urssaf);
            g.ToAttack();
            g.Attack(Urssaf, Player);
            g.ExpectLife(1, 30f);
            g.Finish();
        }

        [Test]
        public void card_maniabilite_pourrie_effect()
        {
            var g = Begin("card_maniabilite_pourrie_effect");
            g.At("turn 1");
            g.Put("Maniabilité pourrie");
            g.At("turn of player 2");
            g.EndTurn();
            g.ExpectTurnOf(2);
            g.Put(Urssaf);
            g.NextPhase();
            g.ExpectTurnOf(1);
            g.Finish();
        }

        [Test]
        public void card_quart_de_smiley_sur_la_main_effect()
        {
            var g = Begin("card_quart_de_smiley_sur_la_main_effect");
            g.At("turn 1");
            g.Put(Fantome);
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(JeuPourri);
            g.At("second turn of player 1");
            g.EndTurn();
            g.Put("Quart de smiley sur la main");
            g.ToAttack();
            g.Attack(Fantome, JeuPourri);
            g.ExpectOut("invocations", 2, JeuPourri);
            g.ExpectLife(2, 28.75f);
            g.Finish();
        }

        [Test]
        public void card_kebab_magique_effect()
        {
            var g = Begin("card_kebab_magique_effect");
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(Urssaf);
            g.ToAttack();
            g.Attack(Urssaf, Player);
            g.ExpectLife(1, 27f);
            g.At("second turn of player 1");
            g.EndTurn();
            g.Put(JeuPourri);
            g.Put("Kebab magique");
            g.ExpectOut("invocations", 1, JeuPourri);
            g.ExpectLife(1, 30f);
            g.Finish();
        }

        [Test]
        public void card_demi_pizza_effect()
        {
            var g = Begin("card_demi_pizza_effect");
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(Urssaf);
            g.ToAttack();
            g.Attack(Urssaf, Player);
            g.ExpectLife(1, 27f);
            g.At("second turn of player 1");
            g.EndTurn();
            g.Put(JeuPourri);
            g.Put("Demi-pizza");
            g.ExpectOut("invocations", 1, JeuPourri);
            g.ExpectLife(1, 30f);
            g.Finish();
        }

        [Test]
        public void card_daffy_sacrifice()
        {
            var g = Begin("card_daffy_sacrifice");
            g.At("turn 1");
            g.Put("Le Hard Corner");
            g.Put("Seb Du Grenier");
            g.Put("Daffy");
            g.ExpectOut("invocations", 1, "Seb Du Grenier");
            g.ExpectIn("invocations", 1, "Daffy");
            g.Finish();
        }

        [Test]
        public void card_mohammad_sacrifice()
        {
            var g = Begin("card_mohammad_sacrifice");
            g.At("turn 1");
            g.Put("Studio de développement");
            g.Put("Joueur Du Grenier");
            g.Put("Mohammad");
            g.ExpectOut("invocations", 1, "Joueur Du Grenier");
            g.ExpectIn("invocations", 1, "Mohammad");
            g.Finish();
        }

        [Test]
        public void card_faux_raccord_effect()
        {
            var g = Begin("card_faux_raccord_effect");
            g.At("turn 1");
            g.Choose(Japon);
            g.Put("Faux raccord");
            g.ExpectIn("field card", 1, Japon);
            g.Finish();
        }

        [Test]
        public void card_le_mot_de_passe_effect()
        {
            var g = Begin("card_le_mot_de_passe_effect");
            g.At("turn 1");
            var pile = g.Zone("pile", 1).Length;
            g.Put("Le mot de passe");
            g.ExpectHandCount(1, 6);
            g.ExpectPileCount(1, pile - 1);
            g.Finish();
        }

        [Test]
        public void card_feuille_effect()
        {
            var g = Begin("card_feuille_effect");
            g.At("turn 1");
            g.Put("Le grenier");
            g.Put("Feuille");
            g.ExpectOut("field card", 1, "Le grenier");
            g.Finish();
        }

        [Test]
        public void card_croisement_des_effluves_effect()
        {
            var g = Begin("card_croisement_des_effluves_effect");
            g.At("turn 1");
            g.Put(JeuPourri);
            g.Put("Le grenier");
            g.Put("Croisement des effluves");
            g.ExpectOut("invocations", 1, JeuPourri);
            g.ExpectOut("field card", 1, "Le grenier");
            g.Finish();
        }

        [Test]
        public void card_plume_de_phenix_effect()
        {
            var g = UrssafAttacks("card_plume_de_phenix_effect", () => _game.Put(Fantome), Fantome);
            g.ExpectOut("invocations", 1, Fantome);
            g.At("second turn of player 1");
            g.EndTurn();
            g.Put("Plume de phénix");
            g.ExpectIn("invocations", 1, Fantome);
            g.Finish();
        }

        [Test]
        public void card_un_delicieux_risotto_effect()
        {
            var g = Begin("card_un_delicieux_risotto_effect");
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(Urssaf);
            g.ToAttack();
            g.Attack(Urssaf, Player);
            g.ExpectLife(1, 27f);
            g.At("second turn of player 1");
            g.EndTurn();
            g.Put(Fantome);
            g.Equip("Main bionique", 1, Fantome);
            g.Put("Un délicieux risotto");
            g.ExpectOut("invocations", 1, Fantome);
            g.ExpectLife(1, 30f);
            g.Finish();
        }

        [Test]
        public void card_youtube_money_effect()
        {
            var g = Begin("card_youtube_money_effect");
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(JeuPourri);
            g.At("second turn of player 1");
            g.EndTurn();
            g.Put("Youtube Money");
            g.ExpectIn("invocations", 1, JeuPourri);
            g.ExpectOut("invocations", 2, JeuPourri);
            g.Finish();
        }

        // ---- fields and actions -----------------------------------------------------------------------------------

        [Test]
        public void card_zozan_kebab_field()
        {
            var g = Begin("card_zozan_kebab_field");
            g.At("turn 1");
            g.Put("Amiral Oméga 3");
            g.Put("Zozan Kebab");
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(Urssaf);
            g.ToAttack();
            g.ExpectDefence(1, "Amiral Oméga 3", 3f);
            g.Attack(Urssaf, "Amiral Oméga 3");
            g.ExpectOut("invocations", 1, "Amiral Oméga 3");
            g.ExpectOut("invocations", 2, Urssaf);
            g.ExpectLife(1, 30f);
            g.Finish();
        }

        [Test]
        public void card_lycee_magique_georges_pompidou_field()
        {
            var g = Begin("card_lycee_magique_georges_pompidou_field");
            g.At("turn 1");
            g.Put("Prof de SVT");
            g.Put("Professeur Rogue-Like");
            g.Put("Lycée magique Georges Pompidou");
            g.At("turn of player 2");
            g.EndTurn();
            g.Put(Urssaf);
            g.ToAttack();
            g.Attack(Urssaf, "Professeur Rogue-Like");
            g.ExpectOut("invocations", 1, "Professeur Rogue-Like");
            g.ExpectLife(1, 29f);
            g.At("second turn of player 1");
            g.EndTurn();
            g.ExpectLife(1, 29.5f);
            g.Finish();
        }

        [Test]
        public void card_fistiland_field()
        {
            var g = Begin("card_fistiland_field");
            g.At("turn 1");
            g.Put("Fistiland");
            g.At("turn of player 2");
            g.EndTurn();
            g.At("second turn of player 1");
            g.Say(true);
            g.EndTurn();
            g.ExpectIn("hand", 1, "Fisti");
            g.Finish();
        }

        [Test]
        public void card_sangoku_special()
        {
            var g = Begin("card_sangoku_special");
            g.At("turn 1");
            g.Put("Fisti");
            g.Put("Sangoku");
            g.UseAction("Sangoku");
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn, attack phase");
            g.ToAttack();
            g.Attack("Fisti", Player);
            g.ExpectLife(2, 25.5f);
            g.Finish();
        }

        [Test]
        public void card_l_elfette_special()
        {
            var g = Begin("card_l_elfette_special");
            g.At("turn 1");
            g.Put("Le Pyro-Barbare");
            g.Put("L'Elfette");
            g.UseAction("L'Elfette");
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn, attack phase");
            g.ToAttack();
            g.Attack("Le Pyro-Barbare", Player);
            g.ExpectLife(2, 25f);
            g.Finish();
        }

        [Test]
        public void card_sheik_point_special()
        {
            var g = UrssafAttacks("card_sheik_point_special", () => _game.Put(Fantome), Fantome);
            g.ExpectOut("invocations", 1, Fantome);
            g.At("second turn of player 1");
            g.EndTurn();
            g.Put("Sheik Point");
            g.UseAction("Sheik Point");
            g.ExpectIn("invocations", 1, Fantome);
            g.ExpectOut("invocations", 1, "Sheik Point");
            g.Finish();
        }

        [Test]
        public void card_passage_secret_dans_le_mur_du_voisin_effect()
        {
            var g = Begin("card_passage_secret_dans_le_mur_du_voisin_effect");
            g.At("turn 1");
            g.Put("Passage secret dans le mur du voisin");
            g.ExpectIn("yellow bin", 1, "Amiral Oméga 3");
            g.ExpectIn("yellow bin", 2, "Amiral Oméga 3");
            g.ExpectHandCount(1, 4);
            g.ExpectHandCount(2, 4);
            g.Finish();
        }

        [Test]
        public void card_granolax_attacked()
        {
            var g = UrssafAttacks("card_granolax_attacked", () =>
            {
                _game.Put("Granolax");
                _game.Put("Starlight Unicorn");
            }, "Granolax");
            g.ExpectOut("invocations", 2, Urssaf);
            g.ExpectLife(2, 29f);
            g.ExpectIn("invocations", 1, "Granolax");
            g.Finish();
        }

        [Test]
        public void card_filtre_degueulasse_fmv_effect()
        {
            var g = Begin("card_filtre_degueulasse_fmv_effect");
            g.At("turn 1");
            g.Put(Fantome);
            g.Put(Japon);
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn");
            g.Put("Filtre dégueulasse FMV");
            g.ToAttack();
            g.Attack(Fantome, Player);
            g.ExpectLife(2, 27f);
            g.Finish();
        }

        [Test]
        public void card_convocation_au_lycee_effect()
        {
            var g = Begin("card_convocation_au_lycee_effect");
            g.At("turn 1");
            g.Put(Urssaf);
            g.Put(Japon);
            g.Put("Convocation au lycée");
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn, attack phase");
            g.ToAttack();
            g.Attack(Urssaf, Player);
            g.ExpectLife(2, 26f);
            g.Finish();
        }

        [Test]
        public void card_mj_corrompu_effect()
        {
            var g = Begin("card_mj_corrompu_effect");
            g.At("turn 1");
            var pile = g.Zone("pile", 1);
            var top = pile.Skip(Math.Max(0, pile.Length - 5)).ToArray();
            g.Put("MJ corrompu");
            g.ExpectOrderWindow("MJ corrompu", top);
            g.Finish();
        }

        [Test]
        public void card_fatalite_effect()
        {
            var g = Begin("card_fatalite_effect");
            var attackers = new[] { Fantome, Urssaf, "Rémi" };
            g.At("turn 1");
            foreach (var attacker in attackers) g.Put(attacker);
            for (var round = 1; round <= 3; round++)
            {
                g.At($"turn of player 2, before attack round {round}");
                g.EndTurn();
                g.At($"turn of player 1, attack round {round}");
                g.EndTurn();
                g.ToAttack();
                foreach (var attacker in attackers) g.Attack(attacker, Player);
            }

            g.ExpectLife(2, 3f);
            g.At("turn of player 2, after three rounds");
            g.EndTurn();
            g.Put(JeuPourri);
            g.At("fifth turn of player 1");
            g.EndTurn();
            g.Put("Fatalité");
            g.ToAttack();
            g.ExpectTargets(Fantome, false, Player);
            g.Finish();
        }

        [Test]
        public void card_le_grenier()
        {
            var g = Begin("card_le_grenier");
            g.At("turn 1");
            g.Put("Le grenier");
            g.At("passing to the second turn");
            g.PassTurns(2);
            g.At("second turn");
            g.ExpectHandCount(1, 7);
            g.Finish();
        }

        [Test]
        public void card_torture_ninja()
        {
            var g = Begin("card_torture_ninja");
            g.At("turn 1");
            g.ExpectHandCount(2, 5);
            g.Put("Torture Ninja");
            g.ExpectLife(2, 25f);
            g.Finish();
        }

        [Test]
        public void turn_label()
        {
            var g = Begin("turn_label");
            g.At("game start");
            g.ExpectLabel("Joueur 1");
            g.At("after the first turn");
            g.EndTurn();
            g.ExpectLabel("Joueur 2");
            g.Finish();
        }
    }
}
