using System.Collections.Generic;
using System.Linq;
using Cards;
using Cards.InvocationCards;
using JDG.Application;
using JDG.Application.Abilities;
using JDG.Application.Abilities.Implementations;
using JDG.Application.Cards;
using JDG.Application.Services;
using JDG.Domain;
using JDG.Domain.Enums;
using JDG.Domain.Events;

namespace JDG.Infrastructure.Cards
{
    /// <summary>
    /// Phase 17-18: Removed CardManager singleton dependency via ICardCollectionProvider.
    /// Phase 24-25: Removed ServiceLocator, using constructor injection.
    /// Phase 7: Added IAbilityProvider for AbilityLibrary → AbilityRegistry migration.
    /// Phase 49: Implements IInGameInvocationCard for complete abstraction.
    /// Phase 105: Added ModernAbilities for IAbility migration.
    /// Phase 118: Removed legacy Abilities list, uses only ModernAbilities.
    /// </summary>
    public class InGameInvocationCard : InGameCard, IInGameInvocationCard
    {
        public InvocationCard BaseInvocationCard;
        private bool blockAttackNextTurn;
        private int remainedAttackThisTurn;
        private bool cancelEffect;

        private const int DefaultNumberAttacksPerTurn = 1;

        // Phase 24-25: Injected dependencies
        private readonly IEventBus _eventBus;

        // Phase 42ag: Required ability provider (legacy AbilityLibrary removed)
        private readonly IAbilityProvider _abilityProvider;

        // Phase 56: Condition provider (replaces ConditionLibrary.Instance)
        private readonly IConditionProvider _conditionProvider;

        /// <summary>
        /// Gets or sets whether the card effect is canceled.
        /// Phase 23: Migrated from static UnityEvent to EventBus.
        /// Phase 24-25: Uses injected _eventBus.
        /// Phase 118: Removed UpdateInvocationCardForAbilities call.
        /// </summary>
        public bool CancelEffect
        {
            get => cancelEffect;
            set
            {
                cancelEffect = value;
                // Phase 118: Removed UpdateInvocationCardForAbilities call
                // Modern abilities check CancelEffect in their CanActivate implementation

                // Phase 24-25: Use injected _eventBus
                var domainOwner = CardOwner;
                _eventBus.Publish(new InvocationCancelledEvent
                {
                    CancelledCard = this,
                    Owner = domainOwner
                });
            }
        }

        /// <summary>
        /// Another card put the invocation on the board: it has no bonus effect as long as it stays there, a change of side
        /// included (rule sheet, « invocation spéciale »).
        /// </summary>
        public bool ArrivedBySpecialSummon { get; set; }

        /// <summary>
        /// What the text of the card does applies. Its conditions to stay on the board apply without it.
        /// </summary>
        public bool HasBonusEffect => !ArrivedBySpecialSummon && !CancelEffect;

        /// <summary>
        /// The card had no bonus effect when it left the board for the yellow bin: what its text says of its destruction does
        /// not happen. Asked there, once its equipment and its special summon are gone.
        /// </summary>
        public bool DiedWithoutBonusEffect { get; set; }

        public bool CanDirectAttack { get; set; }

        public bool CantBeAttack { get; set; }

        public bool Aggro { get; set; }

        private List<Condition> conditions = new List<Condition>();

        /// <summary>
        /// List of modern IAbility implementations for this card.
        /// Phase 118: This is now the only ability list (legacy Abilities removed).
        /// </summary>
        public List<IAbility> ModernAbilities { get; private set; } = new List<IAbility>();

        /// <summary>
        /// Cached abilities as IReadOnlyList<object> for interface implementation.
        /// Phase 145: Added to prevent list allocation on every access.
        /// </summary>
        private IReadOnlyList<object> _abilitiesCache;


        /// <summary>The turns of its holder that ended in this stay of the card on the boards.</summary>
        public int NumberOfTurnOnField { get; set; }

        public int NumberOfDeaths { get; private set; }

        /// <summary>
        /// Gets or sets the number of times this card has been revived.
        /// Used by resurrection abilities with limited revive counts.
        /// Phase 142: Added for domain Card sync.
        /// </summary>
        public int TimesRevived { get; set; }

        /// <summary>
        /// Gets or sets the bonus attacks granted for this turn.
        /// Phase 142: Added for domain Card sync.
        /// </summary>
        public int BonusAttacks { get; set; }

        public InGameEquipmentCard EquipmentCard { get; set; }

        /// <summary>
        /// F60: the ability names of the base card, in order (what IInvocationCardScreen reads).
        /// </summary>
        public IReadOnlyList<AbilityName> AbilityNames =>
            (IReadOnlyList<AbilityName>)BaseInvocationCard?.Abilities ?? System.Array.Empty<AbilityName>();

        /// <summary>
        /// F60: what the rules that depend on the other cards of the board add to the attack now. 0 off the board.
        /// </summary>
        public float AuraAttack { get; set; }

        /// <summary>
        /// F60: what the rules that depend on the other cards of the board add to the defense now. 0 off the board.
        /// </summary>
        public float AuraDefense { get; set; }

        /// <summary>F65: the attack the field card in FieldBonusFrom gives now. 0 when FieldBonusFrom is null.</summary>
        public float FieldAttack { get; set; }

        /// <summary>F65: the defence the field card in FieldBonusFrom gives now. 0 when FieldBonusFrom is null.</summary>
        public float FieldDefense { get; set; }

        /// <summary>
        /// F65: the stars the ability of the card set, for both attack and defence, instead of the base ones
        /// (Daffy, Mohammad: 4.5). Null otherwise, and set back to null when the card leaves the board.
        /// </summary>
        public float? OwnStars { get; set; }

        /// <summary>
        /// What the card divided its own attack by to destroy a field card (Koaloutre-Ornithambas: 2).
        /// 1 otherwise, and again when the card leaves the board.
        /// </summary>
        public float AttackDivisor { get; set; } = 1f;

        /// <summary>The same for the defence (Lolhitler: 2).</summary>
        public float DefenseDivisor { get; set; } = 1f;

        /// <summary>
        /// F65: what the effect cards do to the stars of the card, in the order they were played.
        /// Empty at first, cleared when the card leaves the board.
        /// </summary>
        public List<(InGameEffectCard Source, EffectStarStep Step)> EffectSteps { get; } =
            new List<(InGameEffectCard Source, EffectStarStep Step)>();

        /// <summary>What the effect cards make of these stars, in the order they were played.</summary>
        public (float Attack, float Defense) AfterEffectCards(float attack, float defense)
        {
            foreach (var (_, step) in EffectSteps)
            {
                switch (step)
                {
                    case EffectStarStep.SwapAttackAndDefense:
                        (attack, defense) = (defense, attack);
                        break;
                    case EffectStarStep.HalveDefense:
                        defense -= defense / 2f;
                        break;
                }
            }

            return (attack, defense);
        }

        /// <inheritdoc />
        public (float Attack, float Defense) StarsWithOneCardLessInHand
        {
            get
            {
                var stars = (Attack, Defense);
                foreach (var card in AsOneCard)
                {
                    var perCard = card.EquipmentCard?.ModernEquipmentAbilities?.OfType<HandBasedStatsEquipmentAbility>().FirstOrDefault();
                    if (perCard == null) continue;

                    var (attack, defense) = card.AfterEffectCards(perCard.AttackPerCard, perCard.DefensePerCard);
                    stars = (System.Math.Max(0f, stars.Attack - attack), System.Math.Max(0f, stars.Defense - defense));
                }

                return stars;
            }
        }

        /// <summary>
        /// F59: the field card whose bonus this card holds, or null. A card holds the bonus of at most one
        /// field card, at most once.
        /// </summary>
        public InGameFieldCard FieldBonusFrom { get; set; }

        /// <summary>
        /// Initializes an instance of the InGameInvocationCard.
        /// Phase 24-25: Added dependency injection for IEventBus and ICardCollectionProvider.
        /// Phase 42ag: IAbilityProvider is now required (legacy AbilityLibrary removed).
        /// Phase 56: Added IConditionProvider to replace ConditionLibrary.Instance.
        /// Phase 61: Made IConditionProvider required (removed fallback to legacy singleton).
        /// </summary>
        /// <param name="invocationCard">The base invocation card.</param>
        /// <param name="cardOwner">The owner of the card.</param>
        /// <param name="eventBus">EventBus for publishing domain events.</param>
        /// <param name="cardCollectionService">Not kept: it is null for the cards of a deck built in the menu, so a card must be given the collections it reads.</param>
        /// <param name="abilityProvider">Provider for abilities (required).</param>
        /// <param name="conditionProvider">Provider for conditions (required).</param>
        /// <returns>A new InGameInvocationCard instance.</returns>
        public InGameInvocationCard(
            InvocationCard invocationCard,
            CardOwner cardOwner,
            IEventBus eventBus,
            ICardCollectionProvider cardCollectionService,
            IAbilityProvider abilityProvider,
            IConditionProvider conditionProvider)
        {
            BaseInvocationCard = invocationCard;
            CardOwner = cardOwner;
            _eventBus = eventBus;
            _abilityProvider = abilityProvider;
            _conditionProvider = conditionProvider;
            Reset();
        }

        public CardFamily[] Families { get; set; }

        public float Attack { get; set; }

        public float Defense { get; set; }

        /// <summary>
        /// The stars the card gave to other invocations (L'Elfette, Sangoku): who got them, in which of its stays on the
        /// board, and how many. They stay given when that card leaves; the giver has them again when it leaves the board.
        /// </summary>
        public List<(InGameInvocationCard Receiver, int Stay, int Attack, int Defense)> StarsGiven { get; } =
            new List<(InGameInvocationCard Receiver, int Stay, int Attack, int Defense)>();

        /// <summary>
        /// Another number for each stay of the card on the boards: the stars it was given in one are lost with it. A change of
        /// side goes on with the same stay.
        /// </summary>
        public int Stay { get; set; }

        /// <summary>
        /// Attaque de la tour Eiffel: the invocation that counts as one card with this one, both on the same board. The one that
        /// leaves it keeps the other here until it lands: sacrificed, it takes the other with it.
        /// </summary>
        public InGameInvocationCard CombinedWith { get; set; }

        /// <summary>The card, then the one it is combined with, if any.</summary>
        public IReadOnlyList<InGameInvocationCard> AsOneCard =>
            CombinedWith == null ? new[] { this } : new[] { this, CombinedWith };

        /// <summary>
        /// The card is to be destroyed. « Si votre combinaison est détruite, toutes les cartes qui la composent le sont »: each of the
        /// two undergoes it in its own way, whichever was aimed at. One that leaves ends the combination.
        /// </summary>
        /// <param name="isSaved">Whether the card stays on the board all the same. Asked once for each of the two.</param>
        /// <returns>The ones that leave, to be sent to the yellow bin by the caller.</returns>
        public List<InGameInvocationCard> Undergo(System.Func<InGameInvocationCard, bool> isSaved)
        {
            var both = AsOneCard;
            var leaving = both.Where(card => !isSaved(card)).ToList();
            if (leaving.Count > 0)
                foreach (var card in both) card.CombinedWith = null;
            return leaving;
        }

        /// <summary>
        /// Resets the card to its initial state.
        /// </summary>
        private void Reset()
        {
            title = BaseInvocationCard.Title;
            Description = BaseInvocationCard.Description;
            DetailedDescription = BaseInvocationCard.DetailedDescription;
            type = BaseInvocationCard.Type;
            BaseCard = BaseInvocationCard;
            materialCard = BaseInvocationCard.MaterialCard;
            collector = BaseInvocationCard.Collector;
            NumberOfTurnOnField = 0;
            NumberOfDeaths = 0;
            TimesRevived = 0;
            BonusAttacks = 0;
            remainedAttackThisTurn = DefaultNumberAttacksPerTurn;

            IsControlled = false;

            Attack = BaseInvocationCard.BaseInvocationCardStats.Attack;
            Defense = BaseInvocationCard.BaseInvocationCardStats.Defense;
            Families = BaseInvocationCard.BaseInvocationCardStats.Families;
            EquipmentCard = null;
            IsAffectedByEffectCard = BaseInvocationCard.BaseInvocationCardStats.AffectedByEffect;

            // Phase 61: Use injected provider (fallback removed)
            // Phase 146: Added warning for missing conditions
            conditions = BaseInvocationCard.Conditions
                .Select(conditionName => {
                    var condition = _conditionProvider.GetCondition(conditionName) as Condition;
                    if (condition == null)
                        UnityEngine.Debug.LogWarning($"[InGameInvocationCard] Condition '{conditionName}' not found for card '{title}'");
                    return condition;
                })
                .Where(condition => condition != null)
                .ToList();

            // Phase 118: Populate modern abilities only (legacy Abilities removed)
            // Phase 146: Added warning for missing abilities
            ModernAbilities = BaseInvocationCard.Abilities
                .Select(abilityName => {
                    var ability = _abilityProvider.GetModernAbility(abilityName);
                    if (ability == null)
                        UnityEngine.Debug.LogWarning($"[InGameInvocationCard] Ability '{abilityName}' not found for card '{title}'");
                    return ability;
                })
                .Where(ability => ability != null)
                .ToList();

            // Phase 145: Cache abilities as objects to prevent allocation on every interface access
            _abilitiesCache = ModernAbilities.Cast<object>().ToList().AsReadOnly();
        }
        
        // Phase 118: Removed UpdateInvocationCardForAbilities - no longer needed
        // Modern IAbility implementations don't need a reference to the card

        /// <summary>
        /// Checks if the card can be summoned.
        /// </summary>
        /// <param name="playerCards">The player cards.</param>
        /// <returns>true if can be summoned; otherwise, false.</returns>
        /// <param name="opponentCards">The cards of the other player: some conditions look at both boards.</param>
        public bool CanBeSummoned(IPlayerCardCollection playerCards, IPlayerCardCollection opponentCards)
        {
            return conditions.Count == 0 || conditions.TrueForAll(condition => condition.CanBeSummoned(playerCards, opponentCards));
        }

        /// <summary>
        /// Blocks the card's attack for the next turn.
        /// </summary>
        public void BlockAttack()
        {
            blockAttackNextTurn = true;
        }

        /// <summary>
        /// Unblocks the card's attack.
        /// </summary>
        public void UnblockAttack()
        {
            blockAttackNextTurn = false;
        }

        /// <summary>
        /// True while the attack of the card is blocked (BlockAttack was called and UnblockAttack was not).
        /// </summary>
        public bool IsAttackBlocked => blockAttackNextTurn;

        /// <summary>
        /// The card never attacks again in this duel (Écran de fin nul): unlike BlockAttack, no turn and no move undoes it.
        /// </summary>
        public bool AttackLockedForDuel { get; set; }

        /// <summary>
        /// A Contre card sent the card to the yellow bin: what its text asks « le tour fini » (Papy Grenier) waits for the
        /// end of the turn.
        /// </summary>
        public bool AsksAtTurnEnd { get; set; }

        public bool IsAffectedByEffectCard { get; set; } = true;

        /// <summary>« Insensible aux cartes EFFET jouées par l'adversaire » (Mecha-Granolax), while it has its bonus effect.</summary>
        public bool IgnoresEffectCardsOfOpponent => !IsAffectedByEffectCard && HasBonusEffect;

        public int RemainedAttackThisTurn => remainedAttackThisTurn;

        /// <summary>
        /// Kept wherever the card goes until the next turn starts, unlike the attacks left: a special summon in the same turn
        /// gives no attack back.
        /// </summary>
        public bool HasAttackedThisTurn { get; set; }

        /// <summary>
        /// Sets the remained attack for this turn.
        /// </summary>
        /// <param name="number">The number of remained attacks.</param>
        public void SetRemainedAttackThisTurn(int number)
        {
            remainedAttackThisTurn = number;
        }

        /// <summary>
        /// Increments the number of deaths.
        /// </summary>
        public void IncrementNumberDeaths()
        {
            NumberOfDeaths++;
        }

        /// <summary>Studio de scénaristes Canadien, sent back to the hand by another card: its five destructions start again.</summary>
        public void ResetNumberDeaths()
        {
            NumberOfDeaths = 0;
        }

        /// <summary>
        /// Checks if the card can attack.
        /// </summary>
        /// <returns>true if can attack; otherwise, false.</returns>
        public bool CanAttack()
        {
            return remainedAttackThisTurn > 0 && !IsForbiddenToAttack;
        }

        /// <summary>
        /// A card forbids the attack, whatever the attacks left.
        /// </summary>
        public bool IsForbiddenToAttack =>
            AttackLockedForDuel || EquipmentCard?.PreventsAttack == true || blockAttackNextTurn;

        /// <summary>
        /// Checks if the card has an available action.
        /// Phase 118: Uses ModernAbilities - action abilities can activate when not in passive mode.
        /// </summary>
        /// <returns>true if has action; otherwise, false.</returns>
        public bool HasAction()
        {
            // Phase 118: An ability is an action if it can be manually activated
            // and is not purely passive (doesn't have a specific trigger)
            return ModernAbilities.Any(ability =>
                !(ability is IPassiveAbility passiveAbility) ||
                passiveAbility.Trigger == AbilityTrigger.Continuous);
        }

        /// <summary>
        /// Marks that the card has done an attack this turn, and the one it is combined with: they attack as one card.
        /// </summary>
        public void AttackTurnDone()
        {
            foreach (var card in AsOneCard)
            {
                card.HasAttackedThisTurn = true;
                card.remainedAttackThisTurn--;
            }
        }

     
        /// <summary>
        /// Resets the card for a new turn.
        /// </summary>
        public void ResetNewTurn()
        {
            remainedAttackThisTurn = DefaultNumberAttacksPerTurn;
        }

        /// <summary>
        /// SetEquipmentCard.
        /// Change equipment card.
        /// If user decided to remove an equipment (card = null), one should remove all equipment effect
        /// <param name="card">new equipment card</param>
        /// </summary>
        public void SetEquipmentCard(InGameEquipmentCard card)
        {
            EquipmentCard = card;
        }

        public bool IsControlled { get; private set; }

        /// <summary>
        /// Controls the card.
        /// </summary>
        public void ControlCard()
        {
            IsControlled = true;
        }

        /// <summary>
        /// Frees the card.
        /// </summary>
        public void FreeCard()
        {
            IsControlled = false;
        }

        /// <summary>
        /// Increments the number of turns on the field.
        /// </summary>
        public void IncrementNumberTurnOnField()
        {
            NumberOfTurnOnField++;
            // Phase 118: Removed UpdateInvocationCardForAbilities call
        }

        /// <summary>
        /// Gets the current defense value of the card.
        /// </summary>
        /// <returns>The current defense value.</returns>
        public float GetCurrentDefense()
        {
            return Defense;
        }

        /// <summary>
        /// Gets the current attack value of the card.
        /// </summary>
        /// <returns>The current attack value.</returns>
        public float GetCurrentAttack()
        {
            return Attack;
        }

        #region IInGameInvocationCard Implementation

        /// <summary>
        /// Gets the base attack value from the card definition.
        /// Phase 49: Added for IInGameInvocationCard interface.
        /// Note: BaseInvocationCardStats is a struct (value type), so no ?. operator is needed.
        /// </summary>
        public float BaseAttack => BaseInvocationCard?.BaseInvocationCardStats.Attack ?? 0;

        /// <summary>
        /// Gets the base defense value from the card definition.
        /// Phase 49: Added for IInGameInvocationCard interface.
        /// Note: BaseInvocationCardStats is a struct (value type), so no ?. operator is needed.
        /// </summary>
        public float BaseDefense => BaseInvocationCard?.BaseInvocationCardStats.Defense ?? 0;

        /// <summary>
        /// Gets the abilities as a read-only list of objects.
        /// Phase 49: Explicit implementation for IInGameInvocationCard interface.
        /// Phase 118: Now returns ModernAbilities (legacy Abilities removed).
        /// Phase 145: Now returns cached value to prevent allocation on every access.
        /// </summary>
        IReadOnlyList<object> IInGameInvocationCard.Abilities => _abilitiesCache;

        /// <summary>
        /// Gets the equipment card as an interface type.
        /// Phase 49: Explicit implementation for IInGameInvocationCard interface.
        /// </summary>
        IInGameEquipmentCard IInGameInvocationCard.EquipmentCard => EquipmentCard;

        /// <summary>
        /// Sets the equipment card via interface type.
        /// Phase 72: Added for IInGameInvocationCard interface extension.
        /// Phase 144: Fixed unsafe cast - now logs error instead of silently failing.
        /// Phase 146: Changed to return bool indicating success/failure.
        /// </summary>
        bool IInGameInvocationCard.SetEquipmentCard(IInGameEquipmentCard card)
        {
            if (card == null)
            {
                EquipmentCard = null;
                return true;
            }

            if (card is InGameEquipmentCard equipmentCard)
            {
                EquipmentCard = equipmentCard;
                return true;
            }

            UnityEngine.Debug.LogError($"[InGameInvocationCard.SetEquipmentCard] Expected InGameEquipmentCard but got {card.GetType().Name}. Equipment not assigned.");
            return false;
        }

        /// <summary>
        /// Gets or sets the families via interface type.
        /// Phase 166: No conversion needed - uses domain CardFamily directly.
        /// </summary>
        CardFamily[] IInGameInvocationCard.Families
        {
            get => Families ?? System.Array.Empty<CardFamily>();
            set => Families = value;
        }

        #endregion
    }
}