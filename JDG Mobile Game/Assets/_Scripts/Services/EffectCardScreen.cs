using System;
using System.Collections.Generic;
using System.Linq;
using JDG.Application;
using JDG.Application.Abilities;
using JDG.Application.Cards;
using JDG.Application.Services;
using JDG.Domain.Events;
using JDG.Domain.ValueObjects;
using JDG.Infrastructure.Cards;
using DomainEffectAbilityName = JDG.Domain.Enums.EffectAbilityName;

/// <summary>
/// F58: the card rules of the 19 effect cards carried out on the screen (the two PlayerCards of the scene):
/// when the card can be put down, its choice windows, how long it lasts and how it is undone.
/// The rules are those of the classes of the release 2.1.1 (Units/Effect/EffectAbility/*).
///
/// Life changes only through IPlayerService.SetHealth, clamped to [0, 30]; shields do not change effect damage.
/// Lives in the default assembly: it works on PlayerCards, a MonoBehaviour.
/// </summary>
public class EffectCardScreen : IEffectCardScreen, IDisposable
{
    private const float MaxLife = 30f;
    private const int MaxInvocations = 4;
    private const int OrderedCards = 5;
    private const int HandLimit = 5;
    private const float FamilyKeepCost = 0.5f;

    /// <summary>The 19 screen cards of F58 and the 4 of F64.</summary>
    private static readonly HashSet<DomainEffectAbilityName> Handled = new HashSet<DomainEffectAbilityName>
    {
        DomainEffectAbilityName.LimitHandCardTo5,
        DomainEffectAbilityName.DivideDEFOpponentBy2,
        DomainEffectAbilityName.ApplyFamilyFieldToInvocations,
        DomainEffectAbilityName.CancelFieldCardEffects,
        DomainEffectAbilityName.DestroyOpponentInvocationCard,
        DomainEffectAbilityName.DestroyFieldFor7HalfCost,
        DomainEffectAbilityName.DestroyOneCardByRemovingOneHandCard,
        DomainEffectAbilityName.DestroyEquipmentCard,
        DomainEffectAbilityName.DestroyAllCardsUnderManyConditions,
        DomainEffectAbilityName.GetHPFor1Sacrifice3ATKDEFCondition,
        DomainEffectAbilityName.Get7HalfHPFor1Sacrifice,
        DomainEffectAbilityName.GetBackAllHPBySacrifice5AtkDef,
        DomainEffectAbilityName.ChangeFieldCardFromDeck,
        DomainEffectAbilityName.GetCardFromYellowDeck,
        DomainEffectAbilityName.InvokeCardFromYellowTrash,
        DomainEffectAbilityName.LookAndOrderDeckCards,
        DomainEffectAbilityName.LookOpponentHandCardsAndChangeIt,
        DomainEffectAbilityName.Control1OpponentInvocationCard,
        DomainEffectAbilityName.SwitchAtkDef,
        DomainEffectAbilityName.DoubleAttackPerTurn,
        DomainEffectAbilityName.ManiabilitePourrieSkipAttackForOpponent,
        DomainEffectAbilityName.Add3ShieldsForUser,
        DomainEffectAbilityName.DirectAttackIfUnder5HP,
        DomainEffectAbilityName.ForbidContreThisTurn,
        DomainEffectAbilityName.CombineTwoInvocations
    };

    /// <summary>The three damage cards: the domain applies them, this screen only moves them out at the next turn.</summary>
    private static readonly HashSet<DomainEffectAbilityName> Damage = new HashSet<DomainEffectAbilityName>
    {
        DomainEffectAbilityName.Lose2Point5StarsByInvocations,
        DomainEffectAbilityName.LoseHPBasedOnNumberInvocation,
        DomainEffectAbilityName.Lose1HPPerOpponentHandCards
    };

    private readonly IPlayerService _players;
    private readonly IDialogService _dialogs;
    private readonly ILocalizationService _text;
    private readonly IAbilityExecutor _abilities;

    /// <summary>What a card undoes when it leaves, by card.</summary>
    // System.Action: the game has its own enum named Action (OnePlayer), which hides it here.
    private readonly Dictionary<InGameEffectCard, System.Action> _undo = new Dictionary<InGameEffectCard, System.Action>();

    /// <summary>F65: works the stars of an invocation out again, in one fixed order.</summary>
    private readonly Services.StarOrder _starOrder;

    private readonly IEventBus _eventBus;
    private readonly ICardCollectionService _cards;
    private readonly IDisposable _boardChanged; // the event bus outlives the game scene

    public EffectCardScreen(
        IPlayerService players,
        IDialogService dialogs,
        ILocalizationService text,
        IAbilityExecutor abilities,
        Services.StarOrder starOrder,
        IEventBus eventBus,
        ICardCollectionService cards)
    {
        _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
        _cards = cards ?? throw new ArgumentNullException(nameof(cards));
        _boardChanged = _eventBus.Subscribe<CardLocationChangedEvent>(_ => SendSealsAwayFromAnInvocation());
        _players = players;
        _dialogs = dialogs;
        _text = text;
        _abilities = abilities;
        _starOrder = starOrder ?? throw new ArgumentNullException(nameof(starOrder));
    }

    public void Dispose() => _boardChanged.Dispose();

    public bool Handles(DomainEffectAbilityName name) => Handled.Contains(name);

    #region CanUse

    public bool CanUse(DomainEffectAbilityName name, IPlayerCardCollection owner, IPlayerCardCollection opponent)
    {
        if (!(owner is PlayerCards p) || !(opponent is PlayerCards o)) return false;

        switch (name)
        {
            case DomainEffectAbilityName.DestroyOpponentInvocationCard:
                // Squalala ! can be put down against an empty board, as in 2.1.1 (Apply then has nothing to choose).
                return true;
            case DomainEffectAbilityName.DestroyFieldFor7HalfCost:
                return p.FieldCard != null || o.FieldCard != null;
            case DomainEffectAbilityName.DestroyOneCardByRemovingOneHandCard:
                return OtherHandCards(p, name) > 0 && DestroyableCards(p, o).Any();
            case DomainEffectAbilityName.DestroyEquipmentCard:
                return Equipments(p, o).Any();
            case DomainEffectAbilityName.DestroyAllCardsUnderManyConditions:
                return p.Deck.Count > 0 && p.InvocationCards.Count > 0 && OtherHandCards(p, name) > 0;
            case DomainEffectAbilityName.GetHPFor1Sacrifice3ATKDEFCondition:
                return Sacrificable(p, 3f, name).Any();
            case DomainEffectAbilityName.Get7HalfHPFor1Sacrifice:
                return p.InvocationCards.Count > 0;
            case DomainEffectAbilityName.GetBackAllHPBySacrifice5AtkDef:
                return Sacrificable(p, 5f, name).Any();
            case DomainEffectAbilityName.ChangeFieldCardFromDeck:
                return p.Deck.OfType<InGameFieldCard>().Any();
            case DomainEffectAbilityName.GetCardFromYellowDeck:
                return p.Deck.Count + p.YellowCards.Count > 0;
            case DomainEffectAbilityName.InvokeCardFromYellowTrash:
                return p.InvocationCards.Count < MaxInvocations && p.YellowCards.OfType<InGameInvocationCard>().Any();
            case DomainEffectAbilityName.LookAndOrderDeckCards:
                return p.Deck.Count > 0 || o.Deck.Count > 0;
            case DomainEffectAbilityName.LookOpponentHandCardsAndChangeIt:
                return o.HandCards.Count > 0;
            case DomainEffectAbilityName.Control1OpponentInvocationCard:
                return Affected(o).Any() && p.InvocationCards.Count < MaxInvocations;
            case DomainEffectAbilityName.SwitchAtkDef:
                return p.InvocationCards.Concat(Affected(o)).Any();
            case DomainEffectAbilityName.DoubleAttackPerTurn:
                return p.InvocationCards.Count > 0;
            case DomainEffectAbilityName.CombineTwoInvocations:
                return p.InvocationCards.Count >= 2;
            case DomainEffectAbilityName.ManiabilitePourrieSkipAttackForOpponent:
            case DomainEffectAbilityName.LimitHandCardTo5:
            case DomainEffectAbilityName.ForbidContreThisTurn: // nothing to do here: ContreBoardAdapter hears of the card
                return true;
            case DomainEffectAbilityName.CancelFieldCardEffects:
                // F67: there must be a field card to cancel
                return p.FieldCard != null || o.FieldCard != null;
            case DomainEffectAbilityName.DivideDEFOpponentBy2:
                return Affected(o).Any();
            case DomainEffectAbilityName.ApplyFamilyFieldToInvocations:
                return p.FieldCard != null && p.InvocationCards.Count > 0;
            case DomainEffectAbilityName.Add3ShieldsForUser:
                return p.InvocationCards.Count == 0;
            case DomainEffectAbilityName.DirectAttackIfUnder5HP:
                return _players.GetPlayerState(Who(o)).CurrentHealth < 5f;
            default:
                return false;
        }
    }

    /// <summary>The hand without the card being put down (the one that carries this effect).</summary>
    private static int OtherHandCards(PlayerCards p, DomainEffectAbilityName name) =>
        p.HandCards.Count - (IsInHand(p, name) ? 1 : 0);

    /// <summary>The card that carries this effect is still in the hand: it is not put down yet.</summary>
    private static bool IsInHand(PlayerCards p, DomainEffectAbilityName name) =>
        p.HandCards.Any(card => card is InGameEffectCard effect && Names(effect, name));

    /// <summary>
    /// The invocations of the other player that an effect card can act on: not Mecha-Granolax, « insensible aux cartes
    /// EFFET jouées par l'adversaire ».
    /// </summary>
    private static IEnumerable<InGameInvocationCard> Affected(PlayerCards opponent) =>
        opponent.InvocationCards.Where(invocation => !invocation.IgnoresEffectCardsOfOpponent);

    /// <summary>The cards of both boards that an effect card of <paramref name="p"/> can destroy.</summary>
    private static IEnumerable<InGameCard> DestroyableCards(PlayerCards p, PlayerCards o) =>
        BoardCards(p, o).Except(o.InvocationCards.Except(Affected(o)));

    private static IEnumerable<InGameEquipmentCard> Equipments(PlayerCards p, PlayerCards o) =>
        p.InvocationCards.Concat(o.InvocationCards).Select(invocation => invocation.EquipmentCard).Where(each => each != null);

    /// <summary>The invocations with enough stars once the card that carries this effect has left the hand.</summary>
    private static IEnumerable<InGameInvocationCard> Sacrificable(PlayerCards p, float atLeast, DomainEffectAbilityName name)
    {
        var inHand = IsInHand(p, name);
        return p.InvocationCards.Where(invocation =>
        {
            var (attack, defense) = inHand
                ? invocation.StarsWithOneCardLessInHand
                : (invocation.Attack, invocation.Defense);
            return attack >= atLeast || defense >= atLeast;
        });
    }

    #endregion

    #region Apply

    public void Apply(IInGameEffectCard card, DomainEffectAbilityName name, IPlayerCardCollection owner,
        IPlayerCardCollection opponent, object canvas)
    {
        if (!(owner is PlayerCards p) || !(opponent is PlayerCards o)) return;
        var self = card as InGameEffectCard;

        switch (name)
        {
            case DomainEffectAbilityName.DestroyOpponentInvocationCard:
                Choose(canvas, LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_DESTROY_CARD, Affected(o),
                    chosen => DestroyByEffect(p, o, chosen));
                break;

            case DomainEffectAbilityName.DestroyFieldFor7HalfCost:
                Choose(canvas, LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_DESTROY_FIELD_CARD,
                    new InGameCard[] { p.FieldCard, o.FieldCard }.Where(each => each != null).ToList(),
                    chosen =>
                    {
                        SendToYellowBin(p, o, chosen);
                        ChangeLife(p, -7.5f);
                    });
                break;

            case DomainEffectAbilityName.DestroyOneCardByRemovingOneHandCard:
                Choose(canvas, DiscardTitle(p, 1), p.HandCards,
                    discarded =>
                    {
                        Discard(p, discarded);
                        var board = DestroyableCards(p, o).Where(each => !ReferenceEquals(each, self)).ToList();
                        Choose(canvas, LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_DESTROY_CARD, board,
                            chosen => DestroyByEffect(p, o, chosen));
                    });
                break;

            case DomainEffectAbilityName.DestroyEquipmentCard:
                Choose(canvas, LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_DESTROY_CARD, Equipments(p, o).ToList(),
                    chosen => SendToYellowBin(p, o, chosen));
                break;

            case DomainEffectAbilityName.DestroyAllCardsUnderManyConditions:
                DestroyEverything(p, o, self, canvas);
                break;

            case DomainEffectAbilityName.GetHPFor1Sacrifice3ATKDEFCondition:
                Sacrifice(p, o, Sacrificable(p, 3f, name).ToList(), canvas, () => ChangeLife(p, 15f));
                break;

            case DomainEffectAbilityName.Get7HalfHPFor1Sacrifice:
                Sacrifice(p, o, p.InvocationCards.ToList(), canvas, () => ChangeLife(p, 7.5f));
                break;

            case DomainEffectAbilityName.GetBackAllHPBySacrifice5AtkDef:
                Sacrifice(p, o, Sacrificable(p, 5f, name).ToList(), canvas, () => SetLife(p, MaxLife));
                break;

            case DomainEffectAbilityName.ChangeFieldCardFromDeck:
                Choose(canvas, LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_FIELD, p.Deck.OfType<InGameFieldCard>().ToList(),
                    chosen =>
                    {
                        if (!(chosen is InGameFieldCard field)) return;
                        // F67: the player says on which side the card goes; Faux raccord may take a side that holds one.
                        _dialogs.ShowMessageBox(canvas, new MessageBoxOptions
                        {
                            Title = Text(LocalizationKeys.QUESTION_TITLE),
                            Message = Text(LocalizationKeys.QUESTION_FIELD_SIDE_MESSAGE),
                            ShowPositiveButton = true,
                            PositiveButtonText = Text(LocalizationKeys.BUTTON_MY_FIELD),
                            ShowNegativeButton = true,
                            NegativeButtonText = Text(LocalizationKeys.BUTTON_OPPONENT_FIELD),
                            OnPositive = () => ReplaceFieldCard(p, o, field, p),
                            OnNegative = () => ReplaceFieldCard(p, o, field, o)
                        });
                    });
                break;

            case DomainEffectAbilityName.GetCardFromYellowDeck:
                Choose(canvas, LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_CARD_FROM_DECK_YELLOW,
                    p.Deck.Concat(p.YellowCards).ToList(),
                    chosen =>
                    {
                        if (!p.Deck.Remove(chosen)) p.YellowCards.Remove(chosen);
                        if (chosen is InGameInvocationCard fetched) Services.InvocationCardScreen.OnSentBackToHand(fetched);
                        p.HandCards.Add(chosen);
                    });
                break;

            case DomainEffectAbilityName.InvokeCardFromYellowTrash:
                Choose(canvas, LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_INVOKE,
                    p.YellowCards.OfType<InGameInvocationCard>().ToList(),
                    chosen =>
                    {
                        if (!(chosen is InGameInvocationCard invocation) || p.InvocationCards.Count >= MaxInvocations) return;
                        p.YellowCards.Remove(invocation);
                        Services.InvocationCardScreen.SpecialSummon(p, invocation, _eventBus);
                    });
                break;

            case DomainEffectAbilityName.LookAndOrderDeckCards:
                // An empty pile is not offered: the card would be spent for nothing
                if (p.Deck.Count == 0 || o.Deck.Count == 0)
                {
                    LookAndOrder(p.Deck.Count > 0 ? p : o, canvas);
                    break;
                }

                _dialogs.ShowMessageBox(canvas, new MessageBoxOptions
                {
                    Title = Text(LocalizationKeys.QUESTION_CHOICE_TITLE),
                    Message = Text(LocalizationKeys.QUESTION_CHOICE_SEE_DECK_MESSAGE),
                    ShowPositiveButton = true,
                    PositiveButtonText = Text(LocalizationKeys.BUTTON_MY_DECK),
                    ShowNegativeButton = true,
                    NegativeButtonText = Text(LocalizationKeys.BUTTON_OPPONENT_DECK),
                    OnPositive = () => LookAndOrder(p, canvas),
                    OnNegative = () => LookAndOrder(o, canvas)
                });
                break;

            case DomainEffectAbilityName.LookOpponentHandCardsAndChangeIt:
                LookAtOpponentHand(p, o, canvas);
                break;

            case DomainEffectAbilityName.Control1OpponentInvocationCard:
                Choose(canvas, LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_CONTROLLED_INVOCATION, Affected(o),
                    chosen =>
                    {
                        if (!(chosen is InGameInvocationCard invocation) || p.InvocationCards.Count >= MaxInvocations) return;
                        TakeControl(invocation, o, p);
                        AddUndo(self, () => GiveBack(invocation, p, o));
                    });
                break;

            case DomainEffectAbilityName.SwitchAtkDef:
            {
                var swapped = p.InvocationCards.Concat(Affected(o)).ToList();
                AddStep(swapped, self, EffectStarStep.SwapAttackAndDefense);
                AddUndo(self, () => RemoveStep(swapped, self, p, o));
                break;
            }

            case DomainEffectAbilityName.DoubleAttackPerTurn:
            {
                foreach (var invocation in p.InvocationCards)
                {
                    invocation.BonusAttacks = 1;
                    invocation.SetRemainedAttackThisTurn(2); // BonusAttacks alone is not read by the combat
                }

                AddUndo(self, () =>
                {
                    // Not only those of the time it was played: OnInvocationAdded gives the second attack to the later ones
                    foreach (var invocation in p.InvocationCards.Where(each => each.BonusAttacks > 0))
                    {
                        invocation.BonusAttacks = 0;
                        // The card may leave in the turn it was played (Sauvegarde effacée): the attack not used yet goes with it
                        invocation.SetRemainedAttackThisTurn(System.Math.Max(0, invocation.RemainedAttackThisTurn - 1));
                    }
                });
                break;
            }

            case DomainEffectAbilityName.CombineTwoInvocations:
                _dialogs.ShowCardSelector(canvas, new CardSelectorOptions
                {
                    Title = Text(LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_COMBINE),
                    Cards = p.InvocationCards.Cast<object>().ToList(),
                    ShowOkButton = true,
                    NumberCardSelection = 2,
                    OnOkMultiple = chosen =>
                    {
                        var pair = chosen.OfType<InGameInvocationCard>().ToList();
                        if (pair.Count == 2) Combine(self, pair[0], pair[1]);
                    }
                });
                break;

            case DomainEffectAbilityName.ManiabilitePourrieSkipAttackForOpponent:
                _players.EnableBlockAttack(Who(o));
                AddUndo(self, () => _players.DisableBlockAttack(Who(o)));
                break;

            case DomainEffectAbilityName.Add3ShieldsForUser:
                _players.SetShieldCount(Who(p), 3);
                AddUndo(self, () =>
                {
                    if (!p.EffectCards.Any(each => !ReferenceEquals(each, self) && Names(each, name))) _players.SetShieldCount(Who(p), 0);
                });
                break;

            case DomainEffectAbilityName.DirectAttackIfUnder5HP:
                // CombatService lets one invocation attack the player while the card is in EffectCards
                if (self != null) self.DirectAttacker = null; // played again, it is for another invocation
                break;

            case DomainEffectAbilityName.LimitHandCardTo5:
                // the owner first, the opponent once the window of the owner ends
                LimitHand(p, canvas, () => LimitHand(o, canvas, null));
                break;

            case DomainEffectAbilityName.DivideDEFOpponentBy2:
            {
                var halved = Affected(o).ToList();
                AddStep(halved, self, EffectStarStep.HalveDefense);
                AddUndo(self, () => RemoveStep(halved, self, p, o));
                break;
            }

            case DomainEffectAbilityName.CancelFieldCardEffects:
                // step 1 of the executor takes the bonus back; step 2 gives nothing, the effects are cancelled
                RefreshFieldBonus(p, o);
                break;

            case DomainEffectAbilityName.ApplyFamilyFieldToInvocations:
                RefreshFieldFamilies(p, o);
                break;
        }
    }

    /// <summary>
    /// Attaque de la tour Eiffel: the two count as one card (stars, attacks, destruction) until the card leaves. A combination
    /// broken before that leaves nothing to undo: each has its own stars already.
    /// </summary>
    private void Combine(InGameEffectCard source, InGameInvocationCard one, InGameInvocationCard two)
    {
        (one.CombinedWith, two.CombinedWith) = (two, one);
        _starOrder.Recompute(one);
        AddUndo(source, () =>
        {
            one.CombinedWith = two.CombinedWith = null;
            _starOrder.Recompute(one);
            _starOrder.Recompute(two);
        });
    }

    /// <summary>
    /// F64: a player draws or discards until holding five cards. A short pile does not end the game. More than five:
    /// the player chooses the cards to discard.
    /// </summary>
    private void LimitHand(PlayerCards side, object canvas, System.Action next)
    {
        var count = side.HandCards.Count;
        if (count <= HandLimit)
        {
            for (var held = count; held < HandLimit && side.Deck.Count > 0; held++)
            {
                var top = side.Deck[side.Deck.Count - 1];
                side.HandCards.Add(top);
                side.Deck.RemoveAt(side.Deck.Count - 1);
            }

            next?.Invoke();
            return;
        }

        var excess = count - HandLimit;
        _dialogs.ShowCardSelector(canvas, new CardSelectorOptions
        {
            Title = DiscardTitle(side, excess),
            Cards = side.HandCards.Cast<object>().ToList(),
            ShowOkButton = true,
            NumberCardSelection = excess,
            OnOkMultiple = chosen =>
            {
                var cards = chosen.OfType<InGameCard>().ToList();
                if (cards.Count != excess) return;

                Discard(side, cards.ToArray());
                next?.Invoke();
            }
        });
    }

    /// <summary>
    /// F64: the bonus of the field card of each side is worked out again, with the cancel (or the family) as it stands now.
    /// </summary>
    private void RefreshFieldBonus(PlayerCards a, PlayerCards b)
    {
        if (a.FieldCard != null) _abilities?.ExecuteOnFieldCardChanged(a.FieldCard, a.FieldCard, a, b);
        if (b.FieldCard != null) _abilities?.ExecuteOnFieldCardChanged(b.FieldCard, b.FieldCard, b, a);
    }

    private static bool Names(InGameEffectCard effect, DomainEffectAbilityName name) =>
        effect.EffectAbilityNames.Contains(name);

    /// <summary>
    /// The effects whose end changes what an invocation needs to stay end with the turn, before the cards that cannot stay
    /// leave: Youtube Money gives an invocation back, Filtre dégueulasse FMV (played in the turn before) gives families back,
    /// and an invocation that leaves then takes no other with it (Attaque de la tour Eiffel).
    /// The other ones change nothing to that: they end at the next turn start.
    /// Then, F64: at the end of each turn of its owner, Convocation au lycée asks whether it is kept.
    /// </summary>
    public void OnTurnEnd(IPlayerCardCollection currentPlayer, IPlayerCardCollection opponent, object canvas)
    {
        if (!(currentPlayer is PlayerCards p) || !(opponent is PlayerCards o)) return;

        var ending = p.EffectCards.Where(each => Names(each, DomainEffectAbilityName.Control1OpponentInvocationCard)
                || Names(each, DomainEffectAbilityName.CombineTwoInvocations))
            .Concat(o.EffectCards.Where(each => Names(each, DomainEffectAbilityName.CancelFieldCardEffects)));
        foreach (var effect in ending.ToList()) SendToYellowBin(p, o, effect);

        foreach (var effect in p.EffectCards.Where(each => Names(each, DomainEffectAbilityName.ApplyFamilyFieldToInvocations)).ToList())
        {
            var card = effect;
            _dialogs.ShowMessageBox(canvas, new MessageBoxOptions
            {
                Title = Text(LocalizationKeys.ACTION_TITLE),
                Message = string.Format(Text(LocalizationKeys.ACTION_CONTINUE_APPLY_FAMILY_MESSAGE), "0,5", FamilyKeepCost < 2f ? "" : "s"),
                ShowPositiveButton = true,
                ShowNegativeButton = true,
                OnPositive = () => ChangeLife(p, -FamilyKeepCost),
                OnNegative = () => DropFamily(card, p, o)
            });
        }
    }

    /// <summary>
    /// F64: Convocation au lycée is not kept: it goes to the yellow bin, the invocations get their own families
    /// back and lose the bonus they no longer qualify for.
    /// </summary>
    private void DropFamily(InGameEffectCard card, PlayerCards p, PlayerCards o)
    {
        if (!p.EffectCards.Remove(card)) return;
        p.YellowCards.Add(card);

        RefreshFieldFamilies(p, o);
    }

    /// <summary>
    /// Convocation au lycée came or left: the families of the invocations of its side are worked out again, and the
    /// bonus of the field card with them. Without a field card they have their own ones already.
    /// </summary>
    private void RefreshFieldFamilies(PlayerCards p, PlayerCards o)
    {
        if (p.FieldCard != null) _abilities?.ExecuteOnFieldCardChanged(p.FieldCard, p.FieldCard, p, o);
    }

    /// <summary>
    /// F67: Faux raccord puts the chosen field card from its owner's pile on <paramref name="side"/>.
    /// The field card already there leaves first, with the invocations it names.
    /// The setter hands the card to the ability executor (bonus given, old one taken back);
    /// OnTurnStart and draw abilities of the new field card wait for their own trigger.
    /// </summary>
    private void ReplaceFieldCard(PlayerCards p, PlayerCards o, InGameFieldCard field, PlayerCards side)
    {
        p.Deck.Remove(field);
        if (side.FieldCard != null) SendToYellowBin(p, o, side.FieldCard);
        side.FieldCard = field;
    }

    private void DestroyEverything(PlayerCards p, PlayerCards o, InGameEffectCard self, object canvas)
    {
        var top = p.Deck[p.Deck.Count - 1];
        p.Deck.Remove(top);
        p.YellowCards.Add(top);

        Choose(canvas, LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_SACRIFICE, p.InvocationCards, sacrificed =>
        {
            SendToYellowBin(p, o, sacrificed);
            Choose(canvas, DiscardTitle(p, 1), p.HandCards, discarded =>
            {
                Discard(p, discarded);
                var everything = new List<InGameCard>();
                everything.AddRange(p.InvocationCards);
                everything.AddRange(Affected(o));
                everything.AddRange(new InGameCard[] { p.FieldCard, o.FieldCard }.Where(each => each != null));
                // Mecha-Granolax ignores the card, the equipment it wears does not
                everything.AddRange(o.InvocationCards.Except(Affected(o)).Select(each => each.EquipmentCard).Where(each => each != null));
                everything.AddRange(p.EffectCards.Where(each => !ReferenceEquals(each, self)));
                everything.AddRange(o.EffectCards.Where(each => !ReferenceEquals(each, self)));
                foreach (var card in Services.InvocationCardScreen.OncePerCombination(everything)) DestroyByEffect(p, o, card);
            });
        });
    }

    private void Sacrifice(PlayerCards p, PlayerCards o, List<InGameInvocationCard> candidates, object canvas, System.Action afterwards)
    {
        Choose(canvas, LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_SACRIFICE, candidates, chosen =>
        {
            SendToYellowBin(p, o, chosen);
            afterwards();
        });
    }

    private void LookAndOrder(PlayerCards pile, object canvas)
    {
        var count = Math.Min(OrderedCards, pile.Deck.Count);
        if (count == 0) return;

        var top = Enumerable.Range(0, count).Select(index => pile.Deck[pile.Deck.Count - 1 - index]).ToList();
        _dialogs.ShowCardSelector(canvas, new CardSelectorOptions
        {
            Title = Text(LocalizationKeys.CARDS_SELECTOR_TITLE_CHANGE_ORDER_CARTES),
            Cards = top.Cast<object>().ToList(),
            ShowOkButton = true,
            NumberCardSelection = count,
            ShowOrder = true,
            OnOkMultiple = ordered =>
            {
                if (ordered.Count != count) return;

                var cards = ordered.OfType<InGameCard>().ToList();
                foreach (var card in cards) pile.Deck.Remove(card);
                // the first chosen goes back on top (the top of the pile is the last element)
                for (var index = cards.Count - 1; index >= 0; index--) pile.Deck.Add(cards[index]);
            }
        });
    }

    private void LookAtOpponentHand(PlayerCards p, PlayerCards o, object canvas)
    {
        _dialogs.ShowCardSelector(canvas, new CardSelectorOptions
        {
            Title = Text(LocalizationKeys.CARDS_SELECTOR_TITLE_OPPONENT_CARDS),
            Cards = o.HandCards.Cast<object>().ToList(),
            ShowOkButton = true,
            NumberCardSelection = 0, // only to look at the cards
            OnOkSingle = _ =>
            {
                if (p.HandCards.Count == 0) return;
                _dialogs.ShowMessageBox(canvas, new MessageBoxOptions
                {
                    Title = Text(LocalizationKeys.QUESTION_TITLE),
                    Message = Text(LocalizationKeys.QUESTION_REMOVE_CARD_OPPONENT_HAND_MESSAGE),
                    ShowPositiveButton = true,
                    ShowNegativeButton = true,
                    OnPositive = () => Choose(canvas, LocalizationKeys.CARDS_SELECTOR_TITLE_REMOVE_CARD_FROM_OPPONENT_HAND,
                        o.HandCards, theirs => Choose(canvas, LocalizationKeys.CARDS_SELECTOR_TITLE_REMOVE_CARD_FROM_HAND,
                            p.HandCards, mine =>
                            {
                                Discard(o, theirs);
                                Discard(p, mine);
                            }))
                });
            }
        });
    }

    #endregion

    #region OnTurnStart

    public void OnTurnStart(IPlayerCardCollection currentPlayer, IPlayerCardCollection opponent)
    {
        if (!(currentPlayer is PlayerCards current) || !(opponent is PlayerCards other)) return;

        foreach (var side in new[] { current, other })
        {
            foreach (var effect in side.EffectCards.ToList())
            {
                if (!Leaves(effect) || !TimeEnds(effect, side, current)) continue;

                RunUndo(effect);
                side.EffectCards.Remove(effect);
                side.YellowCards.Add(effect);
                BonusBackAfterCancel(effect, current, other);
            }
        }
    }

    /// <summary>F64: once Filtre dégueulasse FMV is gone, the bonus of the field cards is given back.</summary>
    private void BonusBackAfterCancel(InGameEffectCard effect, PlayerCards a, PlayerCards b)
    {
        if (Names(effect, DomainEffectAbilityName.CancelFieldCardEffects)) RefreshFieldBonus(a, b);
    }

    /// <summary>
    /// The cards this screen moves out at a turn start: the screen cards and the damage cards.
    /// Convocation au lycée stays until its owner answers no (OnTurnEnd).
    /// </summary>
    private static bool Leaves(InGameEffectCard effect) =>
        effect.EffectAbilityNames.Any(name =>
            (Handled.Contains(name) && name != DomainEffectAbilityName.ApplyFamilyFieldToInvocations) || Damage.Contains(name));

    /// <summary>Unless a card says otherwise, it leaves at the start of the next turn.</summary>
    private bool TimeEnds(InGameEffectCard effect, PlayerCards side, PlayerCards current)
    {
        var names = effect.EffectAbilityNames;
        if (names.Contains(DomainEffectAbilityName.ManiabilitePourrieSkipAttackForOpponent)
            || names.Contains(DomainEffectAbilityName.CancelFieldCardEffects))
            return ReferenceEquals(side, current); // the start of the turn of its owner
        if (names.Contains(DomainEffectAbilityName.Add3ShieldsForUser))
            return _players.GetPlayerState(Who(side)).ShieldCount == 0;
        return true;
    }

    /// <summary>
    /// Sceaux magiques « reste sur le terrain tant qu'il n'y a pas d'invocation » (the authors, relayed by a fan forum): it leaves
    /// as soon as one is on the board of its player, put down, summoned by a card or come from the other side.
    /// </summary>
    private void SendSealsAwayFromAnInvocation()
    {
        var (a, b) = (_cards.GetCurrentPlayerCards(), _cards.GetOpponentPlayerCards());
        foreach (var side in new[] { a, b })
        {
            if (side == null || side.InvocationCards.Count == 0) continue;
            foreach (var seals in side.EffectCards.Where(each => Names(each, DomainEffectAbilityName.Add3ShieldsForUser)).ToList())
                SendToYellowBin(a, b, seals);
        }
    }

    private void AddUndo(InGameEffectCard card, System.Action undo)
    {
        if (card == null) return;
        _undo.TryGetValue(card, out var before);
        _undo[card] = before + undo;
    }

    private void RunUndo(InGameEffectCard card)
    {
        if (!_undo.TryGetValue(card, out var undo)) return;
        _undo.Remove(card);
        undo?.Invoke();
    }

    #endregion

    #region Moving cards

    /// <summary>
    /// F69: an effect destroys a card. An invocation that holds Turbo Cradozaure (ProtectFromDestructionEquipmentAbility)
    /// stays where it is: the equipment is detached and goes to the yellow bin of its owner, as in combat (CombatService.Spare).
    /// Every other card goes through <see cref="SendToYellowBin"/>. Sacrifices, discards and the turn-end sweep do not use it.
    /// A card that has left the boards since it was chosen (taken along by another one) is not destroyed a second time.
    /// </summary>
    /// <param name="byEffectCard">An effect card of the player of <paramref name="a"/> does it; false: a Contre card.</param>
    internal void DestroyByEffect(PlayerCards a, PlayerCards b, InGameCard card, bool byEffectCard = true)
    {
        if (!BoardCards(a, b).Contains(card)) return;

        if (!(card is InGameInvocationCard invocation))
        {
            SendToYellowBin(a, b, card, byEffectCard);
            return;
        }

        var (holder, other) = a.InvocationCards.Contains(invocation) ? (a, b) : (b, a);
        var leaving = invocation.Undergo(each =>
        {
            if (byEffectCard && ReferenceEquals(holder, b) && each.IgnoresEffectCardsOfOpponent) return true;
            if (each.EquipmentCard?.ModernEquipmentAbilities?
                    .OfType<JDG.Application.Abilities.Implementations.ProtectFromDestructionEquipmentAbility>().Any() != true) return false;
            TakeEquipmentOff(each, each.EquipmentCard, holder, other);
            return true;
        });
        foreach (var each in leaving) SendToYellowBin(a, b, each, byEffectCard);
    }

    /// <summary>
    /// The invocation gets back what its equipment had changed and lets go of it; the equipment goes to the yellow
    /// bin of the player it belongs to, whichever side the invocation is on.
    /// </summary>
    private void TakeEquipmentOff(InGameInvocationCard invocation, InGameEquipmentCard equipment, PlayerCards holder, PlayerCards other)
    {
        _abilities?.ExecuteOnEquipmentDetached(equipment, invocation, holder, other);
        invocation.SetEquipmentCard(null);
        var home = equipment.CardOwner == Who(holder) ? holder : other;
        if (!home.YellowCards.Contains(equipment)) home.YellowCards.Add(equipment);
    }

    /// <summary>
    /// A card leaves the board it is on for the yellow bin of its owner.
    /// An invocation: its equipment is taken off first, then out of InvocationCards. A field card: FieldCard set to null. An effect card: its undo runs first.
    /// An equipment card: its OnUnequip abilities run, then the invocation lets go of it.
    /// </summary>
    /// <param name="byEffectCard">An effect card of the player of <paramref name="a"/> does it; false: a Contre card.</param>
    internal void SendToYellowBin(PlayerCards a, PlayerCards b, InGameCard card, bool byEffectCard = true)
    {
        PlayerCards effectSide = null, effectOther = null; // F67: the side Convocation au lycée left
        if (card is InGameInvocationCard dying) dying.DiedWithoutBonusEffect = !dying.HasBonusEffect;
        foreach (var side in new[] { a, b })
        {
            var other = ReferenceEquals(side, a) ? b : a;
            switch (card)
            {
                case InGameInvocationCard invocation:
                    if (invocation.EquipmentCard != null && side.InvocationCards.Contains(invocation))
                        TakeEquipmentOff(invocation, invocation.EquipmentCard, side, other);
                    side.InvocationCards.Remove(invocation);
                    break;
                case InGameEffectCard effect:
                    if (side.EffectCards.Contains(effect))
                    {
                        RunUndo(effect);
                        side.EffectCards.Remove(effect);
                        effectSide = side;
                        effectOther = other;
                    }
                    break;
                case InGameFieldCard field:
                    if (ReferenceEquals(side.FieldCard, field))
                    {
                        // F67: the invocations of its side that the field names leave with it, but Mecha-Granolax when an
                        // effect card of the other player destroys the field (DestroyByEffect)
                        var taken = Services.InvocationCardScreen.OncePerCombination(InvocationsNamedBy(field, side));
                        side.FieldCard = null;
                        foreach (var leaving in taken) DestroyByEffect(a, b, leaving, byEffectCard);
                    }
                    break;
                case InGameEquipmentCard equipment:
                    foreach (var holder in side.InvocationCards.Where(each => ReferenceEquals(each.EquipmentCard, equipment)).ToList())
                    {
                        _abilities?.ExecuteOnEquipmentDetached(equipment, holder, side, other);
                        holder.SetEquipmentCard(null);
                    }
                    break;
            }
        }

        var home = card.CardOwner == Who(a) ? a : b;
        if (!home.YellowCards.Contains(card)) home.YellowCards.Add(card);

        if (card is InGameEffectCard gone)
        {
            BonusBackAfterCancel(gone, a, b);
            // F67: the card says « tant que cette carte y subsiste »; once it is in the bin the families go back
            if (effectSide != null && Names(gone, DomainEffectAbilityName.ApplyFamilyFieldToInvocations))
                RefreshFieldFamilies(effectSide, effectOther);
        }
    }

    /// <summary>
    /// F67: the invocations of <paramref name="side"/> that its field card takes along when it leaves, in board order.
    /// A field that names no family (Le grenier: draw bonus only) takes all of them; any other takes those whose
    /// current families hold its own, the ones Convocation au lycée gave included.
    /// </summary>
    internal static List<InGameInvocationCard> InvocationsNamedBy(InGameFieldCard field, PlayerCards side)
    {
        var abilities = field.ModernFieldAbilities;
        var namesNoFamily = abilities != null && abilities.Count > 0
            && abilities.All(each => each is JDG.Application.Abilities.Implementations.DrawBonusFieldAbility);
        return side.InvocationCards
            .Where(each => namesNoFamily || (each.Families != null && each.Families.Contains(field.Family)))
            .ToList();
    }

    /// <summary>
    /// Cards discarded together leave the hand together: an invocation that reaches the yellow bin offers a reaction at
    /// once, which must not count the others.
    /// </summary>
    internal static void Discard(PlayerCards side, params InGameCard[] cards)
    {
        foreach (var card in cards) side.HandCards.Remove(card);
        foreach (var card in cards) side.YellowCards.Add(card);
    }

    /// <summary>The invocation changes side; its new holder can attack with it.</summary>
    internal static void TakeControl(InGameInvocationCard invocation, PlayerCards from, PlayerCards to)
    {
        invocation.ControlCard();
        ChangeSide(invocation, from, to);
    }

    /// <summary>
    /// The control of an invocation ends: it goes back to the board of the player it belongs to, or to their hand when
    /// that board is full. Nothing happens when it has left the board of its holder meanwhile.
    /// </summary>
    internal static void GiveBack(InGameInvocationCard invocation, PlayerCards holder, PlayerCards home)
    {
        if (!holder.InvocationCards.Contains(invocation)) return;

        if (home.InvocationCards.Count >= MaxInvocations)
        {
            Services.InvocationCardScreen.ReturnToHand(invocation, holder, home);
            return;
        }

        invocation.FreeCard();
        ChangeSide(invocation, holder, home);
    }

    private static void ChangeSide(InGameInvocationCard invocation, PlayerCards from, PlayerCards to)
    {
        // Leaving a board clears what the card is by itself; it keeps it on the other one, where only what depends on
        // the board (field card, other invocations, hand) is worked out again
        var (ownStars, attackDivisor, defenseDivisor) = (invocation.OwnStars, invocation.AttackDivisor, invocation.DefenseDivisor);
        var steps = invocation.EffectSteps.ToList();
        var arrivedBySpecialSummon = invocation.ArrivedBySpecialSummon;
        var starsGiven = invocation.StarsGiven.ToList(); // L'Elfette and Sangoku give their stars « sur le terrain »: both boards
        var (stay, turns) = (invocation.Stay, invocation.NumberOfTurnOnField);
        from.InvocationCards.Remove(invocation);
        invocation.ArrivedBySpecialSummon = arrivedBySpecialSummon;
        invocation.StarsGiven.AddRange(starsGiven);
        (invocation.Stay, invocation.NumberOfTurnOnField) = (stay, turns);
        invocation.CombinedWith = null;
        (invocation.OwnStars, invocation.AttackDivisor, invocation.DefenseDivisor) = (ownStars, attackDivisor, defenseDivisor);
        invocation.EffectSteps.AddRange(steps);
        invocation.ResetNewTurn();
        to.InvocationCards.Add(invocation);
        invocation.UnblockAttack(); // after the board: changing side is not a summon (Cicatrice maudite)
    }

    /// <summary>Every card of both boards: invocations, their equipment, effect cards and field cards.</summary>
    internal static IEnumerable<InGameCard> BoardCards(PlayerCards p, PlayerCards o)
    {
        foreach (var side in new[] { p, o })
        {
            foreach (var invocation in side.InvocationCards)
            {
                yield return invocation;
                if (invocation.EquipmentCard != null) yield return invocation.EquipmentCard;
            }

            foreach (var effect in side.EffectCards) yield return effect;
            if (side.FieldCard != null) yield return side.FieldCard;
        }
    }

    /// <summary>F65: the card acts on the stars of these invocations, after their equipment, in the order it was played.</summary>
    private void AddStep(List<InGameInvocationCard> invocations, InGameEffectCard source, EffectStarStep step)
    {
        foreach (var invocation in invocations)
        {
            invocation.EffectSteps.Add((source, step));
            _starOrder.Recompute(invocation);
        }
    }

    /// <summary>F65: the card stops acting on these invocations; the ones still on a board are worked out again.</summary>
    private void RemoveStep(List<InGameInvocationCard> invocations, InGameEffectCard source, PlayerCards p, PlayerCards o)
    {
        foreach (var invocation in invocations)
        {
            invocation.EffectSteps.RemoveAll(each => ReferenceEquals(each.Source, source));
            if (p.InvocationCards.Contains(invocation) || o.InvocationCards.Contains(invocation))
                _starOrder.Recompute(invocation);
        }
    }

    #endregion

    #region Life and windows

    /// <summary>PlayerCards gives its owner only through IPlayerCardCollection.</summary>
    private static JDG.Domain.CardOwner Who(PlayerCards side) =>
        ((IPlayerCardCollection)side).Owner;

    private void ChangeLife(PlayerCards side, float delta) =>
        SetLife(side, _players.GetPlayerState(Who(side)).CurrentHealth + delta);

    private void SetLife(PlayerCards side, float life) =>
        _players.SetHealth(Who(side), Math.Max(0f, Math.Min(MaxLife, life)));

    private string Text(LocalizationKeys key) => _text.GetLocalizedValue(key);

    /// <summary>« Le joueur 1 doit enlever 2 cartes de sa main »: the player and the number of that moment.</summary>
    private string DiscardTitle(PlayerCards side, int count) =>
        string.Format(Text(LocalizationKeys.CARDS_SELECTOR_TITLE_CHOICE_REMOVE_CARDS_FROM_HAND),
            Who(side) == JDG.Domain.CardOwner.Player1 ? "1" : "2", count, count == 1 ? "" : "s");

    private void Choose(object canvas, LocalizationKeys title, IEnumerable<InGameCard> cards, System.Action<InGameCard> chosen) =>
        Choose(canvas, Text(title), cards, chosen);

    /// <summary>A choice window of one card, OK only. Without a card to choose there is no window: nothing could close it.</summary>
    private void Choose(object canvas, string title, IEnumerable<InGameCard> cards, System.Action<InGameCard> chosen)
    {
        var offered = cards.Cast<object>().ToList();
        if (offered.Count == 0) return;

        _dialogs.ShowCardSelector(canvas, new CardSelectorOptions
        {
            Title = title,
            Cards = offered,
            ShowOkButton = true,
            NumberCardSelection = 1,
            OnOkSingle = card =>
            {
                if (card is InGameCard picked) chosen(picked);
            }
        });
    }

    #endregion
}

/// <summary>
/// The tutorial plays a script written against the release 2.1.1 (its own questions, its own cards): the screen of the
/// invocation cards leaves it alone, and so does the Fistiland question before the draw. The effect cards act there as in a game.
/// shortcut: tests the scene by its name; give the tutorial its own rules if it ever needs them.
/// </summary>
public static class TutorialScene
{
    public static bool IsActive => UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "TutoPlayerGame";
}
