using System;
using System.Collections.Generic;
using System.Linq;
using Cards;
using JDG.Application;
using JDG.Application.Abilities.Implementations;
using JDG.Application.Cards;
using JDG.Application.Services;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;
using JDG.Infrastructure.Cards;

namespace Services
{
    /// <summary>
    /// F60: the card rules of the invocations whose ability acts on the screen (the two PlayerCards of the scene):
    /// what happens when the card is put down, when the board changes, when it is attacked, when it goes to the
    /// yellow bin, at the start of a turn, and through "Action spéciale".
    /// The rules are those of the classes of the release 2.1.1 (Units/Invocation/Ability/*).
    ///
    /// It keeps no state outside the cards: the bonuses that depend on the board are stored in
    /// InGameInvocationCard.AuraAttack / AuraDefense, the stars given to other cards in InGameInvocationCard.StarsGiven.
    /// « Le terrain », in the text of a card, is both boards; « votre terrain », « le terrain du joueur » is one (official FAQ of 2018).
    /// Lives in the default assembly: it works on PlayerCards, a MonoBehaviour.
    /// </summary>
    public class InvocationCardScreen : IInvocationCardScreen
    {
        private const int MaxInvocations = 4;
        private const int DeathsBeforeStayingDead = 5;
        private const float BoostedStars = 4.5f;
        private const float AuraStar = 0.5f;
        private const float HalvedBy = 2f;

        private const string BenzaieJeune = "Benzaie jeune";
        private const string StarlightUnicorn = "Starlight Unicorn";
        private const string JoueurDuGrenier = "Joueur Du Grenier";
        private const string SebDuGrenier = "Seb Du Grenier";

        /// <summary>The ability names this screen carries out.</summary>
        private static readonly HashSet<AbilityName> Handled = new HashSet<AbilityName>
        {
            AbilityName.GiveAtkDefToComics,
            AbilityName.CantBeAttackIfComics,
            AbilityName.GetNounoursFromDeck,
            AbilityName.SendAllCardToHands,
            AbilityName.GetPetitePortionDeRizFromDeck,
            AbilityName.InvokeTentacules,
            AbilityName.GetLycéeMagiqueGeorgesPompidouFromDeck,
            AbilityName.SacrificeSebDuGrenierOnHardCornerForAtkDef,
            AbilityName.InvokeDresseurBidulmon,
            AbilityName.GetZozanKebabFromDeck,
            AbilityName.ProtectedBehindStarlightUnicorn,
            AbilityName.GetConvocationAuLyceeFromDeck,
            AbilityName.GetCanardSignal,
            AbilityName.CantBeAttackKill,
            AbilityName.ComesBackFromDeath,
            AbilityName.GiveAtkDefToRpgMember,
            AbilityName.InvokeSebOrJDG,
            AbilityName.GetBenzaieJeuneFromDeck,
            AbilityName.GetEquipmentCardWithoutAttack,
            AbilityName.SacrificeJDGOnStudioDevForAtkDef,
            AbilityName.CopyBenzaieJeune,
            AbilityName.SurviveOneTurn,
            AbilityName.GiveDeathWhenDie,
            AbilityName.ProtectBehindGreaterDef,
            AbilityName.Win1Atk1DefFistiland,
            AbilityName.KillEnemyIfDestroy,
            AbilityName.SacrificeToInvoke,
            AbilityName.GetPatronInfogramesFromDeckYellowTrash,
            AbilityName.ComesBackFromDeath5Times,
            AbilityName.GiveAtkDefToFistilandMember,
            // F63
            AbilityName.GetForetElfesSylvains,
            AbilityName.Draw2Cards,
            AbilityName.Win1Atk1DefDeveloper,
            AbilityName.Win1ATK1DefJaponWith2ATK2DEFCondition,
            // The cards that ask for a sacrifice their player may have to choose, and what they do next
            AbilityName.SacrificeArchibaldVonGrenier,
            AbilityName.SacrificeBenzaieJeune,
            AbilityName.SacrificeJoueurDuGrenier,
            AbilityName.SacrificeSebDuGrenier,
            AbilityName.SacrificeGranolax,
            AbilityName.SacrificeClicheRaciste,
            AbilityName.AddSpatialFromDeck,
            AbilityName.Sacrifice3Atk3Def,
            AbilityName.ChangeFieldWithFieldFromDeck,
            AbilityName.SacrificeDeveloper3Atk3Def,
            AbilityName.SacrificeHardCorner3Atk3Def,
            AbilityName.SacrificeWizard,
            AbilityName.Sacrifice2Japan,
            AbilityName.DestroyFieldATK,
            AbilityName.Sacrifice2Incarnation,
            AbilityName.DestroyFieldDEF,
            AbilityName.KillOpponentInvocation,
            AbilityName.SkipOpponentAttackEveryTurn
        };

        /// <summary>The sacrifice a card asks for when it is put down: how many invocations of its side, and which ones.</summary>
        private static readonly Dictionary<AbilityName, (int Count, Func<InGameInvocationCard, bool> Fits)> Sacrifices =
            new Dictionary<AbilityName, (int Count, Func<InGameInvocationCard, bool> Fits)>
            {
                { AbilityName.SacrificeArchibaldVonGrenier, (1, each => each.Title == "Archibald Von Grenier") },
                { AbilityName.SacrificeBenzaieJeune, (1, each => each.Title == BenzaieJeune) },
                { AbilityName.SacrificeJoueurDuGrenier, (1, each => each.Title == JoueurDuGrenier) },
                { AbilityName.SacrificeSebDuGrenier, (1, each => each.Title == SebDuGrenier) },
                { AbilityName.SacrificeGranolax, (1, each => each.Title == "Granolax" && each.NumberOfDeaths > 0) },
                { AbilityName.SacrificeClicheRaciste, (1, each => each.Title == "Cliché Raciste") },
                { AbilityName.Sacrifice3Atk3Def, (1, HasThreeStars) },
                { AbilityName.SacrificeDeveloper3Atk3Def, (2, each => HasThreeStars(each) && InFamily(each, CardFamily.Developer)) },
                { AbilityName.SacrificeHardCorner3Atk3Def, (2, each => HasThreeStars(each) && InFamily(each, CardFamily.HardCorner)) },
                { AbilityName.SacrificeWizard, (1, each => InFamily(each, CardFamily.Wizard)) },
                { AbilityName.Sacrifice2Japan, (2, each => InFamily(each, CardFamily.Japan)) },
                { AbilityName.Sacrifice2Incarnation, (2, each => InFamily(each, CardFamily.Incarnation)) }
            };

        private readonly IDialogService _dialogs;
        private readonly ILocalizationService _text;

        /// <summary>F65: works the stars of an invocation out again, in one fixed order.</summary>
        private readonly StarOrder _starOrder;

        private readonly IEventBus _eventBus;

        public InvocationCardScreen(IDialogService dialogService, ILocalizationService localizationService, StarOrder starOrder, IEventBus eventBus)
        {
            _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
            _dialogs = dialogService ?? throw new ArgumentNullException(nameof(dialogService));
            _text = localizationService ?? throw new ArgumentNullException(nameof(localizationService));
            _starOrder = starOrder ?? throw new ArgumentNullException(nameof(starOrder));
        }

        public bool Handles(AbilityName name) => !TutorialScene.IsActive && Handled.Contains(name);

        public bool IsScreenCard(IInGameInvocationCard card) =>
            !TutorialScene.IsActive && card is InGameInvocationCard invocation && invocation.AbilityNames.Any(Handled.Contains);

        #region Put down

        public void OnPutDown(IInGameInvocationCard card, IPlayerCardCollection owner, IPlayerCardCollection opponent, object canvas)
        {
            if (TutorialScene.IsActive) return;
            if (!(card is InGameInvocationCard c) || !(owner is PlayerCards p) || !(opponent is PlayerCards o)) return;
            if (!c.HasBonusEffect) return;

            // What the card gives waits until its sacrifice is made
            PaySacrifice(c, p, o, canvas, () => CarryOut(c, p, o, canvas));
        }

        private void CarryOut(InGameInvocationCard c, PlayerCards p, PlayerCards o, object canvas)
        {
            foreach (var name in c.AbilityNames.ToList())
            {
                switch (name)
                {
                    case AbilityName.GetNounoursFromDeck:
                        GetFromPile(p, "Nounours", canvas);
                        break;
                    case AbilityName.GetPetitePortionDeRizFromDeck:
                        GetFromPile(p, "Petite portion de « riz »", canvas);
                        break;
                    case AbilityName.GetLycéeMagiqueGeorgesPompidouFromDeck:
                        GetFromPile(p, "Lycée magique Georges Pompidou", canvas);
                        break;
                    case AbilityName.GetZozanKebabFromDeck:
                        GetFromPile(p, "Zozan Kebab", canvas);
                        break;
                    case AbilityName.GetConvocationAuLyceeFromDeck:
                        GetFromPile(p, "Convocation au lycée", canvas);
                        break;
                    case AbilityName.GetCanardSignal:
                        GetFromPile(p, "Canard-signal", canvas);
                        break;
                    case AbilityName.GetBenzaieJeuneFromDeck:
                        GetFromPile(p, BenzaieJeune, canvas);
                        break;
                    case AbilityName.GetPatronInfogramesFromDeckYellowTrash:
                        GetFromPileOrYellowBin(p, "Patron D'Infogrames", canvas);
                        break;
                    case AbilityName.InvokeTentacules:
                        InvokeFromPile(p, "Tentacules", canvas);
                        break;
                    case AbilityName.InvokeDresseurBidulmon:
                        InvokeFromPile(p, "Dresseur de Bidulmon", canvas);
                        break;
                    case AbilityName.InvokeSebOrJDG:
                        InvokeOneOfFromPile(p, new[] { JoueurDuGrenier, SebDuGrenier }, canvas);
                        break;
                    case AbilityName.SendAllCardToHands:
                        SendAllToHands(p, o, c);
                        break;
                    case AbilityName.SacrificeSebDuGrenierOnHardCornerForAtkDef:
                        OptionalSacrifice(p, o, c, "Le Hard Corner", SebDuGrenier, canvas);
                        break;
                    case AbilityName.SacrificeJDGOnStudioDevForAtkDef:
                        OptionalSacrifice(p, o, c, "Studio de développement", JoueurDuGrenier, canvas);
                        break;
                    case AbilityName.GetEquipmentCardWithoutAttack:
                        GetEquipmentFromPile(p, c, canvas);
                        break;
                    case AbilityName.SacrificeToInvoke:
                        if (CanSwapForYellowBinCard(c, p)) SwapForYellowBinCard(c, p, o, canvas);
                        break;
                    case AbilityName.GetForetElfesSylvains:
                        GetFromPile(p, "Forêt des elfes sylvains", canvas);
                        break;
                    case AbilityName.Draw2Cards:
                        DrawFromPile(p, 2, canvas);
                        break;
                    case AbilityName.AddSpatialFromDeck:
                        GetSpatialFromPile(p, canvas);
                        break;
                    case AbilityName.ChangeFieldWithFieldFromDeck:
                        PutFieldFromPile(p, o, canvas);
                        break;
                    case AbilityName.DestroyFieldATK:
                        DestroyFieldForHalf(c, p, o, true, canvas);
                        break;
                    case AbilityName.DestroyFieldDEF:
                        DestroyFieldForHalf(c, p, o, false, canvas);
                        break;
                    case AbilityName.KillOpponentInvocation:
                        DestroyOpponentInvocation(p, o, canvas);
                        break;
                    case AbilityName.SkipOpponentAttackEveryTurn:
                        SkipAttackOfOne(o, canvas);
                        break;
                }
            }
        }

        /// <summary>
        /// Sends the sacrifice the card asks for to the yellow bin, then goes on. Its player chooses when more
        /// invocations fit than it needs, and is told which ones left when there is nothing to choose. A card that asks for none
        /// goes on at once.
        /// </summary>
        private void PaySacrifice(InGameInvocationCard card, PlayerCards p, PlayerCards o, object canvas, System.Action then)
        {
            var name = card.AbilityNames.FirstOrDefault(Sacrifices.ContainsKey);
            if (!Sacrifices.TryGetValue(name, out var price))
            {
                then();
                return;
            }

            void Pay(List<InGameInvocationCard> sacrificed)
            {
                foreach (var each in sacrificed) SendToYellowBin(p, o, each);
            }

            var candidates = p.InvocationCards.Where(each => !ReferenceEquals(each, card) && price.Fits(each)).ToList();
            if (candidates.Count <= price.Count)
            {
                Pay(candidates);
                if (candidates.Count == 0) then();
                else Inform(canvas, string.Format(Text(LocalizationKeys.INFORMATION_SACRIFICED_CARDS_MESSAGE),
                    string.Join(", ", candidates.Select(each => each.Title)), candidates.Count == 1 ? "" : "s"), then);
                return;
            }

            _dialogs.ShowCardSelector(canvas, new CardSelectorOptions
            {
                Title = string.Format(Text(price.Count == 1 ? LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_SACRIFICE : LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_SACRIFICES), price.Count),
                Cards = candidates.Cast<object>().ToList(),
                ShowOkButton = true,
                NumberCardSelection = price.Count,
                OnOkMultiple = chosen =>
                {
                    var sacrificed = chosen.OfType<InGameInvocationCard>().ToList();
                    if (sacrificed.Count != price.Count) return;
                    Pay(sacrificed);
                    then();
                }
            });
        }

        /// <summary>Alpha V De Gelganech: an invocation of the Spatial family from the pile to the hand.</summary>
        private void GetSpatialFromPile(PlayerCards p, object canvas)
        {
            var found = p.Deck.OfType<InGameInvocationCard>().Where(each => InFamily(each, CardFamily.Spatial)).ToList();
            if (found.Count == 0) return;

            Ask(canvas, string.Format(Text(LocalizationKeys.QUESTION_GET_CARD_FROM_FAMILY_MESSAGE), Text(LocalizationKeys.FAMILY_SPATIAL)), () =>
                ChooseOrInform(canvas, LocalizationKeys.CARDS_SELECTOR_TITLE_DEFAULT_CHOICE_CARD, found,
                    LocalizationKeys.INFORMATION_NO_CARD_GET_FROM_DECK_MESSAGE, chosen =>
                    {
                        if (p.Deck.Remove(chosen)) p.HandCards.Add(chosen);
                    }));
        }

        /// <summary>Dictateur Sympa: a field card of the pile is laid on its side; the one already there leaves first.</summary>
        private void PutFieldFromPile(PlayerCards p, PlayerCards o, object canvas)
        {
            if (!p.Deck.OfType<InGameFieldCard>().Any()) return;

            Ask(canvas, Text(LocalizationKeys.QUESTION_SET_FIELD_CARD_MESSAGE), () =>
                ChooseOrInform(canvas, LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_SET_FIELD, p.Deck.OfType<InGameFieldCard>().ToList(),
                    LocalizationKeys.INFORMATION_NO_FIELD_CARD_SET_MESSAGE, chosen =>
                    {
                        if (!(chosen is InGameFieldCard field) || !p.Deck.Remove(field)) return;

                        if (p.FieldCard != null) SendFieldToYellowBin(p, o);
                        p.FieldCard = field;
                    }, canRefuse: true));
        }

        /// <summary>
        /// Koaloutre-Ornithambas and Lolhitler: a field card of either side is destroyed; the card divides its own
        /// attack (or defence) by 2 and does not attack this turn.
        /// </summary>
        private void DestroyFieldForHalf(InGameInvocationCard card, PlayerCards p, PlayerCards o, bool attack, object canvas)
        {
            if (p.FieldCard == null && o.FieldCard == null) return;

            void Destroy(InGameCard field)
            {
                var side = ReferenceEquals(p.FieldCard, field) ? p : o;
                if (!ReferenceEquals(side.FieldCard, field) || !p.InvocationCards.Contains(card)) return;

                if (attack) card.AttackDivisor = HalvedBy;
                else card.DefenseDivisor = HalvedBy;
                card.SetRemainedAttackThisTurn(0);
                Recompute(p, o);
                SendFieldToYellowBin(side, ReferenceEquals(side, p) ? o : p);
            }

            var half = Text(attack ? LocalizationKeys.YOUR_ATTACK : LocalizationKeys.YOUR_DEFENSE);
            Ask(canvas, string.Format(Text(LocalizationKeys.QUESTION_DIVIDE_TO_DESTROY_FIELD_MESSAGE), half, HalvedBy), () =>
            {
                var fields = new InGameCard[] { p.FieldCard, o.FieldCard }.Where(each => each != null).ToList();
                if (fields.Count == 1) Destroy(fields[0]);
                else if (fields.Count > 1)
                    ChooseOrInform(canvas, LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_DESTROY_FIELD_CARD, fields,
                        LocalizationKeys.INFORMATION_NO_DESTROY_CARD_MESSAGE, Destroy, canRefuse: true);
            });
        }

        /// <summary>
        /// La Mort: an invocation of the opponent goes to the yellow bin. This is an effect, not an attack: Jean-Louis La
        /// Chaussette and the one that wears Hypno-boobs can be chosen (official FAQ of 2018).
        /// </summary>
        private void DestroyOpponentInvocation(PlayerCards p, PlayerCards o, object canvas)
        {
            var targets = o.InvocationCards.ToList();
            if (targets.Count == 0) return;

            Ask(canvas, Text(LocalizationKeys.QUESTION_DESTROY_OPPONENT_INVOCATION_MESSAGE), () =>
            {
                if (targets.Count == 1) Destroy(o, p, targets[0]);
                else
                    ChooseOrInform(canvas, LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_DESTROY_CARD, targets,
                        LocalizationKeys.INFORMATION_NO_DESTROY_CARD_MESSAGE, chosen => Destroy(o, p, (InGameInvocationCard)chosen), canRefuse: true);
            });
        }

        /// <summary>Starlight Unicorn: an invocation of the opponent does not attack during its next turn.</summary>
        private void SkipAttackOfOne(PlayerCards o, object canvas)
        {
            if (o.InvocationCards.Count == 0) return;

            Ask(canvas, Text(LocalizationKeys.QUESTION_SKIP_OPPONENT_ATTACK_MESSAGE), () =>
                ChooseOrInform(canvas, LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_SKIP_ATTACK, o.InvocationCards,
                    LocalizationKeys.INFORMATION_NO_SKIP_ATTACK_MESSAGE, chosen =>
                    {
                        ((InGameInvocationCard)chosen).BlockAttack();
                        Inform(canvas, string.Format(Text(LocalizationKeys.INFORMATION_OPPONENT_CANT_ATTACK_MESSAGE), chosen.Title));
                    }, canRefuse: true));
        }

        /// <summary>Asks, then moves up to n cards, one at a time, from the top of the pile (its last element) to the hand.</summary>
        private void DrawFromPile(PlayerCards p, int count, object canvas)
        {
            var n = Math.Min(count, p.Deck.Count);
            if (n == 0) return;

            Ask(canvas, string.Format(Text(LocalizationKeys.QUESTION_DRAW_CARDS_MESSAGE), n, n == 1 ? "" : "s"), () =>
            {
                for (var i = 0; i < n && p.Deck.Count > 0; i++)
                {
                    var top = p.Deck[p.Deck.Count - 1];
                    p.Deck.RemoveAt(p.Deck.Count - 1);
                    p.HandCards.Add(top);
                }
            });
        }

        /// <summary>The attack of a player can put a choice to the other one, on the screen of the first: it says to whom.</summary>
        private string For(PlayerCards p, string message) =>
            Text(p.IsPlayerOne ? LocalizationKeys.PLAYER_ONE : LocalizationKeys.PLAYER_TWO) + " : " + message;

        /// <summary>Asks, then moves the first card of that title from the pile to the hand.</summary>
        private void GetFromPile(PlayerCards p, string title, object canvas, bool namesThePlayer = false)
        {
            if (!p.Deck.Any(card => card.Title == title)) return;

            var question = string.Format(Text(LocalizationKeys.QUESTION_GET_SPECIFIC_CARD_IN_DECK_MESSAGE), title);
            Ask(canvas, namesThePlayer ? For(p, question) : question, () =>
            {
                var found = p.Deck.FirstOrDefault(card => card.Title == title);
                if (found == null) return; // gone while the question was open

                p.Deck.Remove(found);
                p.HandCards.Add(found);
            });
        }

        /// <summary>Spaghetti: the same, from the pile or the yellow bin.</summary>
        private void GetFromPileOrYellowBin(PlayerCards p, string title, object canvas)
        {
            if (!p.Deck.Concat(p.YellowCards).Any(card => card.Title == title)) return;

            Ask(canvas, string.Format(Text(LocalizationKeys.QUESTION_GET_SPECIFIC_CARD_IN_DECK_AND_YELLOW_MESSAGE), title), () =>
            {
                var fromPile = p.Deck.FirstOrDefault(card => card.Title == title);
                if (fromPile != null)
                {
                    p.Deck.Remove(fromPile);
                    p.HandCards.Add(fromPile);
                    return;
                }

                var fromBin = p.YellowCards.FirstOrDefault(card => card.Title == title);
                if (fromBin == null) return;

                p.YellowCards.Remove(fromBin);
                p.HandCards.Add(fromBin);
            });
        }

        /// <summary>Asks, then puts the invocation of that title from the pile on the board. It gets no OnPutDown.</summary>
        private void InvokeFromPile(PlayerCards p, string title, object canvas)
        {
            if (p.InvocationCards.Count >= MaxInvocations) return;
            if (!p.Deck.OfType<InGameInvocationCard>().Any(card => card.Title == title)) return;

            Ask(canvas, string.Format(Text(LocalizationKeys.QUESTION_INVOKE_SPECIFIC_CARD_MESSAGE), title), () =>
                Invoke(p, p.Deck.OfType<InGameInvocationCard>().FirstOrDefault(card => card.Title == title)));
        }

        /// <summary>Le voisin: one of the given invocations of the pile, asked for, then chosen when both are there.</summary>
        private void InvokeOneOfFromPile(PlayerCards p, string[] titles, object canvas)
        {
            if (p.InvocationCards.Count >= MaxInvocations) return;

            var available = titles
                .Where(title => p.Deck.OfType<InGameInvocationCard>().Any(card => card.Title == title))
                .ToList();
            if (available.Count == 0) return;

            if (available.Count == 1)
            {
                InvokeFromPile(p, available[0], canvas);
                return;
            }

            var names = string.Join(Text(LocalizationKeys.QUESTION_OR_OPTION), available);
            Ask(canvas, string.Format(Text(LocalizationKeys.QUESTION_INVOKE_SPECIFIC_CARD_MESSAGE), names), () =>
            {
                var candidates = available
                    .Select(title => p.Deck.OfType<InGameInvocationCard>().FirstOrDefault(card => card.Title == title))
                    .Where(card => card != null)
                    .Cast<InGameCard>()
                    .ToList();
                ChooseOrInform(canvas, LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_INVOKE, candidates,
                    LocalizationKeys.INFORMATION_NO_INVOKED_CARD_MESSAGE, chosen => Invoke(p, chosen as InGameInvocationCard), canRefuse: true);
            });
        }

        private void Invoke(PlayerCards p, InGameInvocationCard card)
        {
            if (card == null || p.InvocationCards.Count >= MaxInvocations || !p.Deck.Contains(card)) return;

            p.Deck.Remove(card);
            SpecialSummon(p, card, _eventBus);
        }

        /// <summary>Another card puts the invocation on the board, without its bonus effect: the other player may answer (Le cancer).</summary>
        internal static void SpecialSummon(PlayerCards p, InGameInvocationCard card, IEventBus eventBus)
        {
            card.ArrivedBySpecialSummon = true; // before the board: its bonuses are worked out there
            p.InvocationCards.Add(card);
            if (card.HasAttackedThisTurn) card.SetRemainedAttackThisTurn(0); // its death had given its attack back
            eventBus.Publish(new InvocationSpecialSummonedEvent { Invocation = card, Owner = ((IPlayerCardCollection)p).Owner });
        }

        /// <summary>
        /// Bébé Terreur-Nocturne: every other invocation of both sides goes back to the hand of its owner.
        /// F65: its equipment goes first, to the yellow bin of the owner of the equipment: no equipment stays on a board
        /// under a card that is not the one it was put on.
        /// </summary>
        private static void SendAllToHands(PlayerCards p, PlayerCards o, InGameInvocationCard source)
        {
            foreach (var side in new[] { p, o })
            {
                foreach (var invocation in side.InvocationCards.Where(each => !ReferenceEquals(each, source)).ToList())
                {
                    ReturnToHand(invocation, side, ReferenceEquals(side, p) ? o : p);
                }
            }
        }

        /// <summary>
        /// An invocation leaves the board for the hand of the player it belongs to, its equipment first: to the yellow bin,
        /// or to the hand of the player it belongs to (<paramref name="equipmentToHand"/>).
        /// </summary>
        internal static void ReturnToHand(InGameInvocationCard invocation, PlayerCards side, PlayerCards other, bool equipmentToHand = false)
        {
            TakeEquipmentOff(invocation, side, other, equipmentToHand);
            side.InvocationCards.Remove(invocation);
            invocation.CombinedWith = null;
            invocation.FreeCard();
            OnSentBackToHand(invocation);
            HomeOf(invocation, side, other).HandCards.Add(invocation);
        }

        /// <summary>
        /// Another card sends the invocation back to the hand, or fetches it from the yellow bin. Studio de scénaristes Canadien must then be destroyed five
        /// times again (official FAQ of 2018); its own return after a destruction does not come here, nor a change of side,
        /// unless the board of its owner is full: it then goes to the hand and must be put down again.
        /// </summary>
        internal static void OnSentBackToHand(InGameInvocationCard invocation)
        {
            if (Has(invocation, AbilityName.ComesBackFromDeath5Times)) invocation.ResetNumberDeaths();
            invocation.DiedWithoutBonusEffect = false;
        }

        /// <summary>Daffy and Mohammad: with the right field card, an invocation can be sacrificed for 4.5 / 4.5.</summary>
        private void OptionalSacrifice(PlayerCards p, PlayerCards o, InGameInvocationCard card, string fieldTitle, string sacrificedTitle, object canvas)
        {
            if (p.FieldCard == null || p.FieldCard.Title != fieldTitle) return;

            var sacrificed = p.InvocationCards.FirstOrDefault(each => each.Title == sacrificedTitle);
            if (sacrificed == null) return;

            var stars = _text.WithDecimalMark(BoostedStars);
            Ask(canvas, string.Format(Text(LocalizationKeys.QUESTION_SACRIFICE_TO_BOOST_MESSAGE),
                sacrificed.Title, stars, stars, card.Title), () =>
            {
                if (!p.InvocationCards.Contains(sacrificed)) return;

                SendToYellowBin(p, o, sacrificed);
                card.OwnStars = BoostedStars;
                Recompute(p, o);
            });
        }

        /// <summary>Manuel Ferrara: an equipment card of the pile to the hand; the card does not attack this turn.</summary>
        private void GetEquipmentFromPile(PlayerCards p, InGameInvocationCard card, object canvas)
        {
            if (!p.Deck.OfType<InGameEquipmentCard>().Any()) return;

            Ask(canvas, string.Format(Text(LocalizationKeys.QUESTION_GET_TYPE_CARD_MESSAGE), Text(LocalizationKeys.TYPE_EQUIPMENT)), () =>
                ChooseOrInform(canvas, LocalizationKeys.CARDS_SELECTOR_TITLE_DEFAULT_CHOICE_CARD,
                    p.Deck.OfType<InGameEquipmentCard>().Cast<InGameCard>().ToList(),
                    LocalizationKeys.INFORMATION_NO_CARD_GET_FROM_DECK_MESSAGE, chosen =>
                    {
                        p.Deck.Remove(chosen);
                        p.HandCards.Add(chosen);
                        card.SetRemainedAttackThisTurn(0);
                    }, canRefuse: true));
        }

        #endregion

        #region Board

        public void OnInvocationAdded(IInGameInvocationCard added, IPlayerCardCollection side, IPlayerCardCollection other)
        {
            if (added is InGameInvocationCard card) card.AsksAtTurnEnd = false; // back from the yellow bin before the turn ended
            if (TutorialScene.IsActive || !(side is PlayerCards p)) return;

            // Petite portion de riz: « vos cartes INVOCATION peuvent attaquer 2 fois chacune pendant ce tour », one that comes later
            // too. Once: a put-down is announced twice.
            if (added is InGameInvocationCard late && late.BonusAttacks == 0
                && p.EffectCards.Any(each => each.EffectAbilityNames.Contains(EffectAbilityName.DoubleAttackPerTurn)))
            {
                late.BonusAttacks = 1;
                late.SetRemainedAttackThisTurn(late.RemainedAttackThisTurn + 1);
            }

            Recompute(p, other as PlayerCards);
        }

        public void OnInvocationRemoved(IInGameInvocationCard removed, IPlayerCardCollection side, IPlayerCardCollection other)
        {
            if (TutorialScene.IsActive) return;
            if (removed is InGameInvocationCard card)
            {
                card.AuraAttack = 0f;
                card.AuraDefense = 0f;
                card.ArrivedBySpecialSummon = false;
                card.StarsGiven.Clear(); // F65: they go back to it: nothing is taken off the receivers by hand
                card.Stay++;
                card.NumberOfTurnOnField = 0; // Papy Grenier, once back, stays a whole turn again
                if (card.CombinedWith != null) card.CombinedWith.CombinedWith = null; // its own stays until it lands: OnSentToYellowBin
                card.OwnStars = null;
                card.AttackDivisor = 1f;
                card.DefenseDivisor = 1f;
                card.UnblockAttack();
                card.ResetNewTurn(); // back in the hand, it can attack when it is put down again
                card.BonusAttacks = 0;
                if (Has(card, AbilityName.CantBeAttackKill) || Has(card, AbilityName.CantBeAttackIfComics))
                    card.CantBeAttack = false;
                if (Has(card, AbilityName.CanOnlyAttackItself))
                    card.Aggro = false;
            }

            if (side is PlayerCards p) Recompute(p, other as PlayerCards);
        }

        /// <summary>
        /// The bonuses and flags that depend on the boards, for each invocation of both: the bonus is worked out
        /// and stored in the aura, then StarOrder works the stars out again. Called as often as a board changes,
        /// it always ends the same. « Another card » is any other one, of the same title or not.
        /// </summary>
        private void Recompute(PlayerCards one, PlayerCards two)
        {
            var boards = new[] { one, two }.Where(side => side != null).Select(side => side.InvocationCards.ToList()).ToList();
            var both = boards.SelectMany(board => board).ToList();

            // First pass: the additive rules
            foreach (var board in boards)
            foreach (var c in board)
            {
                var stars = 0f;

                // Babs: half a star for each other Comics
                if (InFamily(c, CardFamily.Comics))
                {
                    var givers = board.Count(s => !ReferenceEquals(s, c) && Acts(s, AbilityName.GiveAtkDefToComics));
                    stars += givers * AuraStar;
                }

                // Propriétaire De Fistiland: one star for each other Fistiland of the side
                if (Acts(c, AbilityName.Win1Atk1DefFistiland))
                {
                    stars += board.Count(s => !ReferenceEquals(s, c) && InFamily(s, CardFamily.Fistiland));
                }

                // David Gnouf: one star for each other Developer of the side
                if (Acts(c, AbilityName.Win1Atk1DefDeveloper))
                {
                    stars += board.Count(s => !ReferenceEquals(s, c) && InFamily(s, CardFamily.Developer));
                }

                // Dresseur de Bidulmon: one star for each other Japan of base 2 / 2 « sur le terrain »
                if (Acts(c, AbilityName.Win1ATK1DefJaponWith2ATK2DEFCondition))
                {
                    stars += both.Count(s => !ReferenceEquals(s, c) && InFamily(s, CardFamily.Japan) && IsBase2By2(s));
                }

                c.AuraAttack = stars;
                c.AuraDefense = stars;
            }

            // The stars given (Sangoku, L'Elfette): the giver, while it is on a board, gives some of its base stars to its
            // receivers, on either board, and has them no more. A giver without its bonus effect gives nothing.
            foreach (var giver in both.Where(each => each.HasBonusEffect))
            foreach (var (receiver, stay, attack, defense) in giver.StarsGiven)
            {
                if (both.Contains(receiver) && receiver.Stay == stay)
                {
                    receiver.AuraAttack += attack;
                    receiver.AuraDefense += defense;
                }

                giver.AuraAttack -= attack;
                giver.AuraDefense -= defense;
            }

            // Second pass: the copy (Nounours takes the stars of Benzaie jeune « sur le terrain », of its side first,
            // before her equipment)
            foreach (var board in boards)
            foreach (var c in board)
            {
                if (!Acts(c, AbilityName.CopyBenzaieJeune)) continue;

                var benzaie = board.Concat(both).FirstOrDefault(s => s.Title == BenzaieJeune);
                if (benzaie == null) continue;

                var (benzaieAttack, benzaieDefense) = _starOrder.BeforeEquipment(benzaie);
                var (attack, defense) = _starOrder.BeforeEquipment(c);
                c.AuraAttack += benzaieAttack - attack;
                c.AuraDefense += benzaieDefense - defense;
            }

            // The stars of each card, worked out in the order
            foreach (var c in both)
                _starOrder.Recompute(c);

            // Flags: only the cards that carry these names have theirs set
            foreach (var board in boards)
            foreach (var c in board)
            {
                if (Has(c, AbilityName.CantBeAttackKill))
                    SetCantBeAttack(c, c.HasBonusEffect);

                if (Has(c, AbilityName.CanOnlyAttackItself))
                    c.Aggro = c.HasBonusEffect;

                if (Has(c, AbilityName.CantBeAttackIfComics))
                    SetCantBeAttack(c, c.HasBonusEffect && board.Any(s => !ReferenceEquals(s, c) && InFamily(s, CardFamily.Comics)));
            }
        }

        /// <summary>
        /// The card cannot be attacked by its own rule, or because of its equipment (Hypno-boobs). The equipment keeps
        /// the value of the rule alone: that is what the card gets back when the equipment leaves.
        /// </summary>
        private static void SetCantBeAttack(InGameInvocationCard card, bool own)
        {
            var equipment = card.EquipmentCard;
            if (equipment != null) equipment.CantBeAttackBefore = own;
            card.CantBeAttack = own
                || equipment?.ModernEquipmentAbilities?.OfType<CantBeAttackedEquipmentAbility>().Any() == true;
        }

        #endregion

        #region Attack

        public void ChooseDefender(IInGameInvocationCard attacker, IInGameInvocationCard target, IPlayerCardCollection defenderSide,
            object canvas, System.Action<IInGameInvocationCard> onChosen)
        {
            var protectors = Protectors(target, defenderSide);
            if (protectors.Count < 2)
            {
                onChosen(protectors.FirstOrDefault() ?? target);
                return;
            }

            _dialogs.ShowCardSelector(canvas, new CardSelectorOptions
            {
                Title = For((PlayerCards)defenderSide, string.Format(Text(LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_PROTECTOR), target.Title)),
                Cards = protectors.Cast<object>().ToList(),
                ShowOkButton = true,
                NumberCardSelection = 1,
                OnOkSingle = chosen =>
                {
                    if (chosen is IInGameInvocationCard protector) onChosen(protector);
                }
            });
        }

        public IReadOnlyList<IInGameInvocationCard> Protectors(IInGameInvocationCard target, IPlayerCardCollection defenderSide)
        {
            IReadOnlyList<IInGameInvocationCard> none = Array.Empty<IInGameInvocationCard>();
            if (TutorialScene.IsActive || !(target is InGameInvocationCard t) || !(defenderSide is PlayerCards side))
                return none;

            // Patate: an invocation of its side with a greater defense takes the attack; with two or more, its player chooses
            if (Acts(t, AbilityName.ProtectBehindGreaterDef))
            {
                var protectors = side.InvocationCards.Where(other => !ReferenceEquals(other, t) && other.Defense > t.Defense).ToList();
                if (protectors.Count > 0) return protectors;
            }

            // Granolax: Starlight Unicorn takes the attack
            return Acts(t, AbilityName.ProtectedBehindStarlightUnicorn)
                ? side.InvocationCards.Where(each => !ReferenceEquals(each, t) && each.Title == StarlightUnicorn).Take(1).ToList()
                : none;
        }

        public bool CanBeDestroyedBy(IInGameInvocationCard card, IInGameInvocationCard other) =>
            TutorialScene.IsActive || !(card is InGameInvocationCard c && Acts(c, AbilityName.CantBeAttackKill));

        public void AfterAttack(IReadOnlyList<IInGameInvocationCard> fighters, IReadOnlyList<IInGameInvocationCard> enemies,
            IPlayerCardCollection side, IPlayerCardCollection other)
        {
            if (TutorialScene.IsActive) return;
            if (!(side is PlayerCards p) || !(other is PlayerCards o)) return;

            // Sandrine destroyed, as the defender or as the attacker, takes the other one with her (or its Turbo Cradozaure in its place)
            if (!fighters.OfType<InGameInvocationCard>().Any(each => TakesItsEnemy(each, p, o))) return;

            var enemy = enemies.OfType<InGameInvocationCard>().FirstOrDefault(each => p.InvocationCards.Contains(each) || o.InvocationCards.Contains(each));
            if (enemy == null) return;

            Destroy(p, o, enemy);
            Destroy(o, p, enemy);
        }

        private static bool TakesItsEnemy(InGameInvocationCard card, PlayerCards p, PlayerCards o) =>
            Has(card, AbilityName.KillEnemyIfDestroy) && !card.DiedWithoutBonusEffect
            && !p.InvocationCards.Contains(card) && !o.InvocationCards.Contains(card);

        #endregion

        #region Yellow bin and turn start

        public void OnSentToYellowBin(IInGameInvocationCard card, IPlayerCardCollection owner, IPlayerCardCollection opponent, object canvas)
        {
            if (TutorialScene.IsActive) return;
            if (!(card is InGameInvocationCard c) || !(owner is PlayerCards p)) return;

            var combined = c.CombinedWith;
            c.CombinedWith = null;
            CarryOutDeath(c, p, canvas);

            // Attaque de la tour Eiffel: a sacrificed card takes the other one with it. A destruction has already ended the
            // combination, and reached both (InGameInvocationCard.Undergo)
            if (combined == null || !(opponent is PlayerCards o)) return;

            Destroy(p, o, combined);
            Destroy(o, p, combined);
        }

        private void CarryOutDeath(InGameInvocationCard c, PlayerCards p, object canvas)
        {
            // F65: the stars given went back when the giver left the board (its StarsGiven was cleared then)
            if (c.DiedWithoutBonusEffect) return;

            // Jean-Marc Soul: back to the hand every time. Studio de scénaristes Canadien: until it died five times.
            if (Has(c, AbilityName.ComesBackFromDeath)
                || (Has(c, AbilityName.ComesBackFromDeath5Times) && c.NumberOfDeaths < DeathsBeforeStayingDead))
            {
                p.YellowCards.Remove(c);
                p.HandCards.Add(c);
            }

            // Papy Grenier: La Mort comes from the pile. Sent there by a Contre card, he asks when the turn ends
            if (Has(c, AbilityName.GiveDeathWhenDie) && !c.AsksAtTurnEnd)
            {
                GetFromPile(p, "La Mort", canvas, namesThePlayer: true);
            }
        }

        public void OnTurnStart(IPlayerCardCollection currentPlayer, IPlayerCardCollection opponent, object canvas)
        {
            if (TutorialScene.IsActive) return;
            if (!(currentPlayer is PlayerCards p) || !(opponent is PlayerCards o)) return;

            // Bébé Terreur-Nocturne sends everything back again at the start of the turn of its owner
            foreach (var c in p.InvocationCards.ToList())
            {
                if (p.InvocationCards.Contains(c) && Acts(c, AbilityName.SendAllCardToHands))
                {
                    SendAllToHands(p, o, c);
                }
            }

            // Starlight Unicorn: once at each turn of its owner
            if (p.InvocationCards.Any(c => Acts(c, AbilityName.SkipOpponentAttackEveryTurn)))
                SkipAttackOfOne(o, canvas);
        }

        /// <summary>
        /// The cards that cannot "subsister" without another card stay until the turn in progress ends (the makers' video):
        /// they leave here, whatever made the need go missing. The sweep repeats because one leaving can take away
        /// what another needs.
        /// </summary>
        public void SendAwayWhatCannotStay(IPlayerCardCollection currentPlayer, IPlayerCardCollection opponent)
        {
            if (TutorialScene.IsActive) return;
            if (!(currentPlayer is PlayerCards p) || !(opponent is PlayerCards o)) return;

            while (true)
            {
                var leaving = new List<(PlayerCards side, InGameInvocationCard card)>();
                foreach (var side in new[] { p, o })
                {
                    leaving.AddRange(side.InvocationCards.Where(c => CannotStay(side, ReferenceEquals(side, p) ? o : p, c)).Select(c => (side, c)));
                }

                if (leaving.Count == 0) break;

                foreach (var (side, c) in leaving) SendToYellowBin(side, ReferenceEquals(side, p) ? o : p, c);
            }
        }

        /// <summary>Papy Grenier leaves while the screen is still that of his player, whom he asks a question.</summary>
        public void OnTurnEnd(IPlayerCardCollection currentPlayer, IPlayerCardCollection opponent, object canvas)
        {
            if (TutorialScene.IsActive) return;
            if (!(currentPlayer is PlayerCards p) || !(opponent is PlayerCards o)) return;

            // Papy Grenier stays one turn, with or without his bonus effect: NumberOfTurnOnField has just been raised for the
            // side whose turn ends
            foreach (var side in new[] { p, o })
            {
                foreach (var c in side.InvocationCards.ToList())
                {
                    if (side.InvocationCards.Contains(c)
                        && Has(c, AbilityName.SurviveOneTurn) && c.NumberOfTurnOnField >= 1)
                    {
                        SendToYellowBin(side, ReferenceEquals(side, p) ? o : p, c);
                    }
                }
            }

            foreach (var side in new[] { p, o })
            {
                foreach (var c in side.YellowCards.OfType<InGameInvocationCard>().Where(each => each.AsksAtTurnEnd).ToList())
                {
                    c.AsksAtTurnEnd = false;
                    if (!c.DiedWithoutBonusEffect && Has(c, AbilityName.GiveDeathWhenDie)) GetFromPile(side, "La Mort", canvas, namesThePlayer: true);
                }
            }
        }

        /// <summary>The card needs another card « sur le terrain » (both boards) or « sur votre terrain », or yellow bin content, that is not there. This limit is no bonus effect: it holds without one.</summary>
        private static bool CannotStay(PlayerCards side, PlayerCards other, InGameInvocationCard c)
        {
            var board = side.InvocationCards;
            var both = board.Concat(other.InvocationCards).ToList();
            bool NoneTitled(params string[] titles) => !both.Any(s => titles.Contains(s.Title, StringComparer.Ordinal));
            bool NoOtherInFamily(IEnumerable<InGameInvocationCard> where, CardFamily family) => !where.Any(s => !ReferenceEquals(s, c) && InFamily(s, family));

            return (Has(c, AbilityName.CantLiveWithoutBenzaieOrBenzaieJeune) && NoneTitled(BenzaieJeune, "Benzaie"))
                || (Has(c, AbilityName.CantLiveWithoutJDG) && NoneTitled(JoueurDuGrenier))
                || (Has(c, AbilityName.CantLiveWithoutGranolaxOrMechaGranolax) && NoneTitled("Granolax", "Mecha-Granolax"))
                || (Has(c, AbilityName.CantLiveWithoutComics) && NoOtherInFamily(both, CardFamily.Comics))
                || (Has(c, AbilityName.CantLiveWithoutHuman) && NoOtherInFamily(board, CardFamily.Human))
                || (Has(c, AbilityName.CantLiveWithoutJapon) && NoOtherInFamily(board, CardFamily.Japan))
                || (c.BaseInvocationCard != null && c.BaseInvocationCard.Conditions.Contains(ConditionName.TenDeathYellowTrash)
                    && side.YellowCards.OfType<InGameInvocationCard>().Count() < 10);
        }

        #endregion

        #region Action

        public bool HasAction(IInGameInvocationCard card) =>
            !TutorialScene.IsActive
            && card is InGameInvocationCard c
            && (Acts(c, AbilityName.GiveAtkDefToRpgMember)
                || Acts(c, AbilityName.GiveAtkDefToFistilandMember)
                || Acts(c, AbilityName.SacrificeToInvoke));

        public bool CanUseAction(IInGameInvocationCard card, IPlayerCardCollection owner, IPlayerCardCollection opponent)
        {
            if (TutorialScene.IsActive) return false;
            if (!(card is InGameInvocationCard c) || !(owner is PlayerCards p) || !(opponent is PlayerCards o)) return false;

            if (Acts(c, AbilityName.GiveAtkDefToRpgMember) && CanGiveStars(c, p, o, CardFamily.Rpg)) return true;
            if (Acts(c, AbilityName.GiveAtkDefToFistilandMember) && CanGiveStars(c, p, o, CardFamily.Fistiland)) return true;
            return Acts(c, AbilityName.SacrificeToInvoke) && CanSwapForYellowBinCard(c, p);
        }

        public void UseAction(IInGameInvocationCard card, IPlayerCardCollection owner, IPlayerCardCollection opponent, object canvas)
        {
            if (TutorialScene.IsActive) return;
            if (!(card is InGameInvocationCard c) || !(owner is PlayerCards p) || !(opponent is PlayerCards o)) return;

            if (Acts(c, AbilityName.GiveAtkDefToRpgMember) && CanGiveStars(c, p, o, CardFamily.Rpg))
                GiveStars(c, p, o, CardFamily.Rpg, canvas);
            else if (Acts(c, AbilityName.GiveAtkDefToFistilandMember) && CanGiveStars(c, p, o, CardFamily.Fistiland))
                GiveStars(c, p, o, CardFamily.Fistiland, canvas);
            else if (Acts(c, AbilityName.SacrificeToInvoke) && CanSwapForYellowBinCard(c, p))
                SwapForYellowBinCard(c, p, o, canvas);
        }

        /// <summary>Sangoku and L'Elfette: stars are left to give, and another invocation of the family is « sur le terrain ».</summary>
        private static bool CanGiveStars(InGameInvocationCard giver, PlayerCards p, PlayerCards o, CardFamily family) =>
            StarsLeft(giver) != (0, 0) && Receivers(giver, p, o, family).Any();

        /// <summary>The base stars of the giver that it has not given yet.</summary>
        private static (int Attack, int Defense) StarsLeft(InGameInvocationCard giver) =>
            ((int)giver.BaseAttack - giver.StarsGiven.Sum(gift => gift.Attack), (int)giver.BaseDefense - giver.StarsGiven.Sum(gift => gift.Defense));

        // Not Nounours while she copies Benzaie jeune: the copy would replace the stars given
        private static IEnumerable<InGameInvocationCard> Receivers(InGameInvocationCard giver, PlayerCards p, PlayerCards o, CardFamily family)
        {
            var both = p.InvocationCards.Concat(o.InvocationCards).ToList();
            return both.Where(each => !ReferenceEquals(each, giver) && InFamily(each, family)
                && !(Acts(each, AbilityName.CopyBenzaieJeune) && both.Any(other => other.Title == BenzaieJeune)));
        }

        /// <summary>
        /// One use of the action: a receiver, then how many stars of attack and of defence. The action can be used again, for
        /// another receiver or the same one, as long as stars are left.
        /// </summary>
        private void GiveStars(InGameInvocationCard giver, PlayerCards p, PlayerCards o, CardFamily family, object canvas)
        {
            System.Action<object> give = chosen =>
            {
                if (!(chosen is InGameInvocationCard receiver) || !p.InvocationCards.Contains(giver)) return;

                var left = StarsLeft(giver);
                AskHowMany(canvas, LocalizationKeys.QUESTION_GIVE_ATK_MESSAGE, receiver, left.Attack, attack =>
                    AskHowMany(canvas, LocalizationKeys.QUESTION_GIVE_DEF_MESSAGE, receiver, left.Defense, defense =>
                    {
                        if (attack + defense == 0)
                        {
                            Inform(canvas, LocalizationKeys.INFORMATION_NO_WIN_STARS_MESSAGE);
                            return;
                        }

                        giver.StarsGiven.Add((receiver, receiver.Stay, attack, defense));
                        Recompute(p, o);
                    }));
            };

            _dialogs.ShowMessageBox(canvas, new MessageBoxOptions
            {
                Title = Text(LocalizationKeys.ACTION_CONFIRM_TITLE),
                Message = Text(LocalizationKeys.ACTION_CONFIRM_TRANSFER_ATK_DEF_MESSAGE),
                ShowPositiveButton = true,
                ShowNegativeButton = true,
                OnPositive = () => _dialogs.ShowCardSelector(canvas, new CardSelectorOptions
                {
                    Title = Text(LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_RECEIVER_CARD),
                    Cards = Receivers(giver, p, o, family).Cast<object>().ToList(),
                    ShowPositiveButton = true,
                    ShowNegativeButton = true,
                    NumberCardSelection = 1,
                    // "Oui" confirms the choice on the screen; the OK button of the window does the same thing
                    OnPositiveSingle = give,
                    OnOkSingle = give,
                    OnNegative = () => Inform(canvas, LocalizationKeys.INFORMATION_NO_WIN_STARS_MESSAGE)
                })
            });
        }

        /// <summary>
        /// Asks how many stars to give, a button for each number; nothing is asked when none is left.
        /// shortcut: three buttons, so 2 stars of each at most (L'Elfette and Sangoku are 2/2), a giver with more needs another window
        /// </summary>
        private void AskHowMany(object canvas, LocalizationKeys question, InGameInvocationCard receiver, int left, System.Action<int> then)
        {
            if (left == 0)
            {
                then(0);
                return;
            }

            _dialogs.ShowMessageBox(canvas, new MessageBoxOptions
            {
                Title = Text(LocalizationKeys.QUESTION_TITLE),
                Message = string.Format(Text(question), receiver.Title, left),
                IgnoresDoubleTap = true, // the second question opens where the first one was answered
                ShowPositiveButton = true,
                PositiveButtonText = left.ToString(),
                OnPositive = () => then(left),
                ShowOkButton = left == 2,
                OkButtonText = "1",
                OnOk = () => then(1),
                ShowNegativeButton = true,
                NegativeButtonText = "0",
                OnNegative = () => then(0)
            });
        }

        /// <summary>Sheik Point: a non-collector invocation of the yellow bin can come back (Where, not TakeWhile).</summary>
        private static bool CanSwapForYellowBinCard(InGameInvocationCard card, PlayerCards p) =>
            p.InvocationCards.Contains(card) && p.YellowCards.OfType<InGameInvocationCard>().Any(each => !each.Collector);

        private void SwapForYellowBinCard(InGameInvocationCard card, PlayerCards p, PlayerCards o, object canvas)
        {
            Ask(canvas, string.Format(Text(LocalizationKeys.QUESTION_INVOKE_NON_COLLECTOR_BY_SACRFICE_MESSAGE), card.Title), () =>
                ChooseOrInform(canvas, LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_INVOKE,
                    p.YellowCards.OfType<InGameInvocationCard>().Where(each => !each.Collector).Cast<InGameCard>().ToList(),
                    LocalizationKeys.INFORMATION_NO_INVOKED_CARD_MESSAGE, chosen =>
                    {
                        if (!(chosen is InGameInvocationCard invocation) || !p.InvocationCards.Contains(card)) return;

                        SendToYellowBin(p, o, card);
                        p.YellowCards.Remove(invocation);
                        SpecialSummon(p, invocation, _eventBus);
                    }, canRefuse: true));
        }

        #endregion

        #region Helpers

        private static IReadOnlyList<AbilityName> NamesOf(InGameInvocationCard card) => card.AbilityNames;

        /// <summary>The text of the card holds this ability, whether it applies now or not.</summary>
        private static bool Has(InGameInvocationCard card, AbilityName name) => NamesOf(card).Contains(name);

        /// <summary>The card, on a board, does what this ability says.</summary>
        private static bool Acts(InGameInvocationCard card, AbilityName name) => Has(card, name) && card.HasBonusEffect;

        private static bool InFamily(InGameInvocationCard card, CardFamily family) =>
            card.Families != null && Array.IndexOf(card.Families, family) >= 0;

        /// <summary>At least 3 stars of attack or of defence, with the bonuses of the moment.</summary>
        private static bool HasThreeStars(InGameInvocationCard card) => card.Attack >= 3f || card.Defense >= 3f;

        /// <summary>The base stats of the card (what a bonus never changes) are both 2.</summary>
        private static bool IsBase2By2(InGameInvocationCard card)
        {
            if (card.BaseInvocationCard == null) return false;

            var stats = card.BaseInvocationCard.BaseInvocationCardStats;
            return stats.Attack == 2 && stats.Defense == 2;
        }

        /// <summary>The side of the player the card belongs to.</summary>
        internal static PlayerCards HomeOf(InGameCard card, PlayerCards a, PlayerCards b) =>
            card.CardOwner == ((IPlayerCardCollection)a).Owner ? a : b;

        /// <summary>
        /// An invocation leaves the board for the yellow bin of the player it belongs to, its equipment first.
        /// </summary>
        private static void SendToYellowBin(PlayerCards side, PlayerCards other, InGameInvocationCard card)
        {
            if (!side.InvocationCards.Contains(card)) return;

            TakeEquipmentOff(card, side, other);
            side.InvocationCards.Remove(card);
            HomeOf(card, side, other).YellowCards.Add(card);
        }

        /// <summary>
        /// An invocation is destroyed, with the one it is combined with, unless Turbo Cradozaure saves it: the equipment then
        /// leaves alone.
        /// </summary>
        private void Destroy(PlayerCards side, PlayerCards other, InGameInvocationCard card)
        {
            if (!side.InvocationCards.Contains(card)) return;

            var leaving = card.Undergo(each =>
            {
                if (each.EquipmentCard?.ModernEquipmentAbilities?.OfType<ProtectFromDestructionEquipmentAbility>().Any() != true) return false;
                TakeEquipmentOff(each, side, other);
                return true;
            });
            foreach (var each in leaving) SendToYellowBin(side, other, each);
            Recompute(side, other);
        }

        /// <summary>
        /// Cards that the same thing destroys: two combined ones count once, for the destruction of the first is that of both
        /// (a Turbo Cradozaure would be lost to the first and miss for the second).
        /// </summary>
        internal static List<InGameCard> OncePerCombination(IReadOnlyCollection<InGameCard> cards) =>
            cards.Where((card, index) => !(card is InGameInvocationCard { CombinedWith: { } other })
                || !cards.Take(index).Any(each => ReferenceEquals(each, other))).ToList();

        /// <summary>
        /// The field card of a side leaves for the yellow bin of its owner, with the invocations of that side it names,
        /// as when an effect card destroys it.
        /// </summary>
        private void SendFieldToYellowBin(PlayerCards side, PlayerCards other)
        {
            var field = side.FieldCard;
            var taken = EffectCardScreen.InvocationsNamedBy(field, side);
            side.FieldCard = null;
            foreach (InGameInvocationCard leaving in OncePerCombination(taken)) Destroy(side, other, leaving);

            HomeOf(field, side, other).YellowCards.Add(field);
        }

        /// <summary>
        /// The invocation gets back what its equipment had changed and lets go of it; the equipment goes to the yellow
        /// bin (or the hand) of the player it belongs to. The stars follow when the invocation leaves the board.
        /// </summary>
        internal static void TakeEquipmentOff(InGameInvocationCard invocation, PlayerCards a, PlayerCards b, bool toHand = false)
        {
            invocation.DiedWithoutBonusEffect = !invocation.HasBonusEffect; // before the equipment that cancelled it leaves
            var equipment = invocation.EquipmentCard;
            if (equipment == null) return;

            invocation.CanDirectAttack = equipment.CanDirectAttackBefore;
            invocation.CantBeAttack = equipment.CantBeAttackBefore;
            if (invocation.CancelEffect != equipment.CancelEffectBefore)
                invocation.CancelEffect = equipment.CancelEffectBefore;
            equipment.GivenAttack = 0f;
            equipment.GivenDefense = 0f;

            invocation.SetEquipmentCard(null);
            var home = HomeOf(equipment, a, b);
            (toHand ? home.HandCards : home.YellowCards).Add(equipment);
        }

        private string Text(LocalizationKeys key) => _text.GetLocalizedValue(key);

        /// <summary>A question with "Oui" and "Non"; only "Oui" does something.</summary>
        private void Ask(object canvas, string message, System.Action onYes)
        {
            _dialogs.ShowMessageBox(canvas, new MessageBoxOptions
            {
                Title = Text(LocalizationKeys.QUESTION_TITLE),
                Message = message,
                ShowPositiveButton = true,
                ShowNegativeButton = true,
                OnPositive = onYes
            });
        }

        private void Inform(object canvas, LocalizationKeys message) => Inform(canvas, Text(message));

        private void Inform(object canvas, string message, System.Action onOk = null)
        {
            _dialogs.ShowMessageBox(canvas, new MessageBoxOptions
            {
                Title = Text(LocalizationKeys.INFORMATION_TITLE),
                Message = message,
                ShowOkButton = true,
                OnOk = onOk
            });
        }

        /// <summary>A choice window of one card, confirmed with "Oui" (the OK button of the window does the same). Nothing left to choose: the message says so. <paramref name="canRefuse"/> adds a "Non" that does nothing but show this message.</summary>
        private void ChooseOrInform(object canvas, LocalizationKeys title, IEnumerable<InGameCard> cards,
            LocalizationKeys none, System.Action<InGameCard> chosen, bool canRefuse = false)
        {
            System.Action<object> pick = card =>
            {
                if (card is InGameCard picked) chosen(picked);
            };

            // No answer could close a window without any card
            var offered = cards.Cast<object>().ToList();
            if (offered.Count == 0)
            {
                Inform(canvas, none);
                return;
            }

            _dialogs.ShowCardSelector(canvas, new CardSelectorOptions
            {
                Title = Text(title),
                Cards = offered,
                ShowPositiveButton = true,
                ShowNegativeButton = canRefuse,
                NumberCardSelection = 1,
                OnPositiveSingle = pick,
                OnOkSingle = pick,
                OnNegative = () => Inform(canvas, none),
            });
        }

        #endregion
    }
}
